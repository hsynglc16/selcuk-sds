using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class OrganizationControllersTests
{
    private static TermsController Terms(OrgFixture f) => new(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId)));

    private static RoleAssignmentsController Roles(OrgFixture f, int actorId) =>
        new(f.Db, new FakeCurrentUser(actorId), new AuditLogger(f.Db, new FakeCurrentUser(actorId)));

    [Fact]
    public async Task Term_lifecycle_moves_forward_only_and_is_audited()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Terms(f);

        var created = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2027-2028", Season = TermSeason.Fall,
            StartDate = new DateOnly(2027, 9, 20), EndDate = new DateOnly(2028, 1, 28)
        }, CancellationToken.None);
        var term = Assert.IsType<TermDto>(Assert.IsType<OkObjectResult>(created.Result).Value);
        Assert.Equal(TermStatus.Draft, term.Status);
        Assert.Equal("2027-2028 Güz", term.Label);

        foreach (var expected in new[] { TermStatus.Active, TermStatus.Closed, TermStatus.Archived })
        {
            var advanced = await controller.Advance(term.Id, CancellationToken.None);
            Assert.Equal(expected, Assert.IsType<TermDto>(Assert.IsType<OkObjectResult>(advanced.Result).Value).Status);
        }

        var locked = await controller.Advance(term.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(locked.Result).StatusCode);
        Assert.Equal(3, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.TermStatusChanged));
    }

    [Fact]
    public async Task Term_create_rejects_duplicate_and_bad_dates()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Terms(f);

        var duplicate = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2026-2027", Season = TermSeason.Fall, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 1)
        }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(duplicate.Result).StatusCode);

        var badDates = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2028-2029", Season = TermSeason.Fall, StartDate = new DateOnly(2028, 9, 1), EndDate = new DateOnly(2028, 8, 1)
        }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badDates.Result).StatusCode);
    }

    [Fact]
    public async Task Department_can_have_only_one_active_head_and_assignment_renews_stamp()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Roles(f, f.DeanId);

        var second = await controller.Assign(new AssignRoleRequest { UserId = f.OutsiderId, Role = OrgRole.DepartmentHead, DepartmentId = f.BmId }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(second.Result).StatusCode);

        var current = await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.HeadBmId);
        Assert.IsType<OkObjectResult>((await controller.Revoke(current.Id, CancellationToken.None)).Result);

        var stampBefore = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp;
        var assigned = await controller.Assign(new AssignRoleRequest { UserId = f.OutsiderId, Role = OrgRole.DepartmentHead, DepartmentId = f.BmId }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(assigned.Result);
        Assert.NotEqual(stampBefore, (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp);
    }

    [Fact]
    public async Task Last_dean_and_own_role_cannot_be_revoked()
    {
        var f = await OrgFixture.CreateAsync();
        var deanRole = await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.DeanId);

        var self = await Roles(f, f.DeanId).Revoke(deanRole.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(self.Result).StatusCode);

        var byOther = await Roles(f, f.HeadBmId).Revoke(deanRole.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(byOther.Result).StatusCode);
    }
}
