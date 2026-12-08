using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class AccessScopeServiceTests
{
    [Fact]
    public async Task Profile_combines_roles_and_ignores_revoked_assignments()
    {
        var f = await OrgFixture.CreateAsync();
        var revoked = await f.Db.OfferingStaff.SingleAsync(s => s.UserId == f.AssistantId && s.OfferingId == f.ClosedOfferingId);
        revoked.RevokedAt = DateTime.UtcNow;
        await f.Db.SaveChangesAsync();

        var profile = await new AccessScopeService(f.Db, new FakeCurrentUser(f.AssistantId)).GetProfileAsync();

        Assert.False(profile.IsFacultyManagement);
        Assert.Empty(profile.HeadOfDepartmentIds);
        Assert.Equal(StaffRole.Assistant, profile.OfferingRoles[f.ActiveOfferingId]);
        Assert.False(profile.OfferingRoles.ContainsKey(f.ClosedOfferingId));
    }

    [Fact]
    public async Task VisibleOfferings_are_scoped_per_role()
    {
        var f = await OrgFixture.CreateAsync();

        async Task<List<int>> VisibleFor(int userId) =>
            await (await new AccessScopeService(f.Db, new FakeCurrentUser(userId)).VisibleOfferingsAsync()).Select(o => o.Id).ToListAsync();

        Assert.Equal(4, (await VisibleFor(f.DeanId)).Count);
        Assert.Equal(new[] { f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId }.Order(), (await VisibleFor(f.HeadBmId)).Order());
        Assert.Equal(new[] { f.EemOfferingId }, await VisibleFor(f.HeadEemId));
        Assert.Empty(await VisibleFor(f.OutsiderId));
    }

    [Fact]
    public async Task ExamContext_returns_department_and_term_status()
    {
        var f = await OrgFixture.CreateAsync();
        var service = new AccessScopeService(f.Db, new FakeCurrentUser(f.DeanId));

        var ctx = await service.GetExamContextAsync(f.ClosedExamId);

        Assert.Equal(new OfferingContext(f.ClosedOfferingId, f.BmId, TermStatus.Closed), ctx);
        Assert.Null(await service.GetExamContextAsync(999_999));
    }

    [Fact]
    public async Task AuditLogger_row_is_saved_with_the_business_change()
    {
        var f = await OrgFixture.CreateAsync();
        var audit = new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId));
        var user = await f.Db.Users.SingleAsync(u => u.Id == f.OutsiderId);

        user.FullName = "Değişti";
        audit.Record(AuditActions.UserUpdated, "User", user.Id, oldValues: new { FullName = "outsider" },
            newValues: new { user.FullName }, reason: "  test  ", departmentId: f.BmId);
        await f.Db.SaveChangesAsync();

        var row = await f.Db.AuditLogs.SingleAsync();
        Assert.Equal(f.DeanId, row.ActorUserId);
        Assert.Equal(f.OutsiderId.ToString(), row.EntityId);
        Assert.Equal(f.BmId, row.DepartmentId);
        Assert.Equal("test", row.Reason);
        Assert.Contains("\"fullName\":\"outsider\"", row.OldValuesJson);
        Assert.Contains("Değişti", row.NewValuesJson);
    }
}
