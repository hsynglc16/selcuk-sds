using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Yönerge §8 kabul kriterleri: test adları kriterlerle birebir.</summary>
public class AcceptanceCriteriaTests
{
    private static AccessScopeService AccessFor(OrgFixture f, int userId) => new(f.Db, new FakeCurrentUser(userId));

    private static System.Reflection.MethodInfo Action(string controller, string action) =>
        FilterHarness.ScopedActions().Single(m => m.DeclaringType!.Name == controller && m.Name == action);

    private static OfferingsController Offerings(OrgFixture f, int userId) => new(
        f.Db, AccessFor(f, userId), new FakeCurrentUser(userId), new AuditLogger(f.Db, new FakeCurrentUser(userId)),
        new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
        new OutcomeSetService(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(userId)), new FakeCurrentUser(userId)),
        NullLogger<OfferingsController>.Instance);

    [Fact]
    public async Task Instructor_cannot_access_another_instructors_offering()
    {
        var f = await OrgFixture.CreateAsync();

        var ownExam = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "Get"), f.ActiveExamId);
        var otherExam = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "Get"), f.EemExamId);
        var otherOffering = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("OfferingsController", "Get"), f.EemOfferingId);

        Assert.Null(ownExam);
        Assert.Equal(404, FilterHarness.StatusOf(otherExam));
        Assert.Equal(404, FilterHarness.StatusOf(otherOffering));
    }

    [Fact]
    public async Task DepartmentHead_cannot_access_other_department()
    {
        var f = await OrgFixture.CreateAsync();
        var access = AccessFor(f, f.HeadBmId);

        Assert.Null(await FilterHarness.RunAsync(access, Action("OfferingsController", "Get"), f.ActiveOfferingId));
        Assert.Equal(404, FilterHarness.StatusOf(await FilterHarness.RunAsync(access, Action("OfferingsController", "Get"), f.EemOfferingId)));

        var users = new UsersController(f.Db, access, new TemporaryPasswordService(new BCryptPasswordHasher(4)),
            new AuditLogger(f.Db, new FakeCurrentUser(f.HeadBmId)), new FakeCurrentUser(f.HeadBmId), new FakeStaffDirectory());
        var list = Assert.IsType<OkObjectResult>((await users.List(CancellationToken.None)).Result);
        var visible = Assert.IsAssignableFrom<IReadOnlyList<UserDto>>(list.Value);
        Assert.DoesNotContain(visible, u => u.HomeDepartmentId == f.EemId);

        var create = await users.Create(new SaveUserRequest
        {
            PersonnelId = "X1", FullName = "Yeni", Email = "yeni@selcuk.edu.tr", HomeDepartmentId = f.EemId
        }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(create.Result).StatusCode);
    }

    [Fact]
    public async Task Responsible_can_assign_and_revoke_assistant()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Offerings(f, f.ResponsibleId);

        var added = await controller.AddAssistant(f.ActiveOfferingId, new AssignStaffRequest { UserId = f.OutsiderId }, CancellationToken.None);
        var dto = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(added.Result).Value);
        var staff = Assert.Single(dto.Staff, s => s.UserId == f.OutsiderId);
        Assert.Equal(StaffRole.Assistant, staff.Role);

        var nowAllowed = await FilterHarness.RunAsync(AccessFor(f, f.OutsiderId), Action("ExamController", "Get"), f.ActiveExamId);
        Assert.Null(nowAllowed);

        var removed = await controller.RemoveAssistant(f.ActiveOfferingId, staff.Id, CancellationToken.None);
        Assert.IsType<OkObjectResult>(removed.Result);

        var revokedAccess = await FilterHarness.RunAsync(AccessFor(f, f.OutsiderId), Action("ExamController", "Get"), f.ActiveExamId);
        Assert.Equal(404, FilterHarness.StatusOf(revokedAccess));

        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffAssigned || a.Action == AuditActions.StaffRevoked));
    }

    [Fact]
    public async Task Assistant_cannot_assign_another_assistant()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await FilterHarness.RunAsync(AccessFor(f, f.AssistantId), Action("OfferingsController", "AddAssistant"), f.ActiveOfferingId);
        Assert.Equal(403, FilterHarness.StatusOf(result));
    }

    [Fact]
    public async Task Assistant_cannot_change_department_or_faculty_settings()
    {
        var f = await OrgFixture.CreateAsync();
        var profile = await AccessFor(f, f.AssistantId).GetProfileAsync();
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageDepartments, new AccessTarget(f.BmId)));
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageFacultySettings, new AccessTarget()));
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageCatalogCourses, new AccessTarget(f.BmId)));

        // Faculty settings endpoints are protected by the FacultyManagement policy (fm claim), which assistants never get.
        foreach (var type in new[] { typeof(DepartmentsController), typeof(GradingRulesController), typeof(OpticalSettingsController), typeof(TermsController) })
        {
            var writes = type.GetMethods().Where(m => m.GetCustomAttributes(typeof(HttpMethodAttribute), true)
                .Cast<HttpMethodAttribute>().Any(a => !a.HttpMethods.Contains("GET")));
            Assert.All(writes, m => Assert.Contains(
                m.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>(),
                a => a.Policy == Policies.FacultyManagement));
        }

        Assert.Contains(typeof(RoleAssignmentsController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>(), a => a.Policy == Policies.FacultyManagement);
    }

    [Fact]
    public async Task Archived_term_rejects_all_writes()
    {
        var f = await OrgFixture.CreateAsync();
        var access = AccessFor(f, f.ResponsibleId);
        foreach (var action in FilterHarness.ScopedActions().Where(m => m.DeclaringType!.Name == "ExamController" && FilterHarness.HttpMethodOf(m) != "GET"))
        {
            var result = await FilterHarness.RunAsync(access, action, f.ArchivedExamId);
            Assert.Equal(409, FilterHarness.StatusOf(result));
        }
    }

    [Fact]
    public async Task Closed_term_requires_reason_for_score_correction()
    {
        var f = await OrgFixture.CreateAsync();
        var update = Action("ExamController", "UpdateStudentScore");

        Assert.Null(await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), update, f.ClosedExamId));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(AccessFor(f, f.AssistantId), update, f.ClosedExamId)));
        Assert.Equal(409, FilterHarness.StatusOf(await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "UploadFiles"), f.ClosedExamId)));

        var controller = new ExamController(
            f.Db,
            new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
            new MatchingService(f.Db, NullLogger<MatchingService>.Instance),
            new AuditLogger(f.Db, new FakeCurrentUser(f.ResponsibleId)),
            NullLogger<ExamController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.Items[ScopeAuthorizationFilter.ContextItemKey] = new OfferingContext(f.ClosedOfferingId, f.BmId, TermStatus.Closed);

        var noReason = await controller.UpdateStudentScore(f.ClosedExamId, 1, new UpdateStudentScoreRequest { BonusScore = 5 }, CancellationToken.None);
        var problem = Assert.IsType<ObjectResult>(noReason.Result);
        Assert.Equal(400, problem.StatusCode);
        Assert.Equal(0, await f.Db.AuditLogs.CountAsync());
    }
}
