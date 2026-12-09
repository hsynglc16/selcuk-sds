using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class UsersAndOfferingsControllersTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    private UsersController Users(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId), new FakeStaffDirectory());

    private PasswordResetsController Resets(OrgFixture f, int actorId) => new(
        f.Db,
        new PasswordResetService(f.Db, new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(actorId)), NullLogger<PasswordResetService>.Instance),
        new AccessScopeService(f.Db, new FakeCurrentUser(actorId)),
        new FakeCurrentUser(actorId));

    private static OfferingsController Offerings(OrgFixture f, int actorId) => CreateOfferingsController(f, actorId);

    internal static OfferingsController CreateOfferingsController(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)),
        new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
        new OutcomeSetService(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId)),
        NullLogger<OfferingsController>.Instance);

    [Fact]
    public async Task Head_creates_user_in_own_department_with_one_time_temporary_password()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Users(f, f.HeadBmId).Create(new SaveUserRequest
        {
            PersonnelId = "30001", FullName = "Yeni Hoca", Email = "Yeni@Selcuk.edu.tr", HomeDepartmentId = f.BmId
        }, CancellationToken.None);

        var created = Assert.IsType<CreateUserResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
        Assert.Equal("yeni@selcuk.edu.tr", created.User.Email);
        Assert.True(created.User.MustChangePassword);
        Assert.Null(PasswordRules.Validate(created.TemporaryPassword));

        var stored = await f.Db.Users.SingleAsync(u => u.Id == created.User.Id);
        Assert.True(_hasher.Verify(created.TemporaryPassword, stored.PasswordHash));
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.UserCreated).ToListAsync());
    }

    [Fact]
    public async Task Instructor_without_org_role_cannot_list_users()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Users(f, f.ResponsibleId).List(CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Cannot_deactivate_self_and_deactivation_renews_stamp()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Users(f, f.HeadBmId);

        var self = await controller.Deactivate(f.HeadBmId, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(self.Result).StatusCode);

        var before = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp;
        Assert.IsType<OkObjectResult>((await controller.Deactivate(f.OutsiderId, CancellationToken.None)).Result);
        var after = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId);
        Assert.False(after.IsActive);
        Assert.NotEqual(before, after.SecurityStamp);
    }

    [Fact]
    public async Task Password_reset_request_goes_to_head_of_users_department()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.PasswordResetRequests.Add(new PasswordResetRequest { UserId = f.ResponsibleId });
        await f.Db.SaveChangesAsync();
        var requestId = (await f.Db.PasswordResetRequests.SingleAsync()).Id;

        var eemList = await Resets(f, f.HeadEemId).List(PasswordResetStatus.Pending, CancellationToken.None);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(Assert.IsType<OkObjectResult>(eemList.Result).Value));

        var eemApprove = await Resets(f, f.HeadEemId).Approve(requestId, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(eemApprove.Result).StatusCode);

        var bmApprove = await Resets(f, f.HeadBmId).Approve(requestId, CancellationToken.None);
        var approval = Assert.IsType<PasswordResetApprovalResponse>(Assert.IsType<OkObjectResult>(bmApprove.Result).Value);
        Assert.False(string.IsNullOrWhiteSpace(approval.TemporaryPassword));
    }

    [Fact]
    public async Task Head_creates_offering_and_assigns_responsible_but_not_in_closed_term()
    {
        var f = await OrgFixture.CreateAsync();
        var course = new Course { DepartmentId = f.BmId, CourseCode = "BIL401", CourseName = "Yapay Zeka" };
        f.Db.Courses.Add(course);
        await f.Db.SaveChangesAsync();

        var closedTermId = await f.Db.AcademicTerms.Where(t => t.Status == TermStatus.Closed).Select(t => t.Id).SingleAsync();
        var closed = await Offerings(f, f.HeadBmId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = closedTermId }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(closed.Result).StatusCode);

        var created = await Offerings(f, f.HeadBmId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = f.ActiveTermId }, CancellationToken.None);
        var offering = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(created.Result).Value);

        var added = await Offerings(f, f.HeadBmId).AddResponsible(offering.Id, new AssignStaffRequest { UserId = f.OutsiderId }, CancellationToken.None);
        var withStaff = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(added.Result).Value);
        Assert.Contains(withStaff.Staff, s => s.UserId == f.OutsiderId && s.Role == StaffRole.Responsible);

        var eemHead = await Offerings(f, f.HeadEemId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = f.ActiveTermId }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(eemHead.Result).StatusCode);
    }

    [Fact]
    public async Task Last_responsible_cannot_be_removed()
    {
        var f = await OrgFixture.CreateAsync();
        var staffId = await f.Db.OfferingStaff
            .Where(s => s.OfferingId == f.ActiveOfferingId && s.Role == StaffRole.Responsible)
            .Select(s => s.Id).SingleAsync();

        var result = await Offerings(f, f.HeadBmId).RemoveResponsible(f.ActiveOfferingId, staffId, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Head_replaces_responsible_and_manages_assistants_with_audit()
    {
        var f = await OrgFixture.CreateAsync();
        var oldStaffId = await f.Db.OfferingStaff
            .Where(s => s.OfferingId == f.ActiveOfferingId && s.Role == StaffRole.Responsible && s.RevokedAt == null)
            .Select(s => s.Id).SingleAsync();

        // Replace = add the new responsible first, then remove the old one (the last one cannot be removed).
        var added = await Offerings(f, f.HeadBmId).AddResponsible(f.ActiveOfferingId, new AssignStaffRequest { UserId = f.OutsiderId }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(added.Result);
        var removed = await Offerings(f, f.HeadBmId).RemoveResponsible(f.ActiveOfferingId, oldStaffId, CancellationToken.None);
        var afterReplace = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(removed.Result).Value);
        Assert.Equal(new[] { f.OutsiderId }, afterReplace.Staff.Where(s => s.Role == StaffRole.Responsible).Select(s => s.UserId));

        var assistant = await Offerings(f, f.HeadBmId).AddAssistant(f.ActiveOfferingId, new AssignStaffRequest { UserId = f.ResponsibleId }, CancellationToken.None);
        var withAssistant = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(assistant.Result).Value);
        var assistantStaff = withAssistant.Staff.Single(s => s.UserId == f.ResponsibleId);
        Assert.Equal(StaffRole.Assistant, assistantStaff.Role);

        var revoked = await Offerings(f, f.HeadBmId).RemoveAssistant(f.ActiveOfferingId, assistantStaff.Id, CancellationToken.None);
        Assert.IsType<OkObjectResult>(revoked.Result);

        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffAssigned));
        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffRevoked));
    }

    [Fact]
    public async Task Offering_list_mine_returns_only_assigned_offerings()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Offerings(f, f.HeadBmId).List(termId: null, mine: true, CancellationToken.None);
        var items = Assert.IsAssignableFrom<IReadOnlyList<OfferingDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Empty(items);

        var all = await Offerings(f, f.HeadBmId).List(termId: f.ActiveTermId, mine: false, CancellationToken.None);
        var allItems = Assert.IsAssignableFrom<IReadOnlyList<OfferingDto>>(Assert.IsType<OkObjectResult>(all.Result).Value);
        Assert.Equal(new[] { f.ActiveOfferingId }, allItems.Select(o => o.Id));
    }
}
