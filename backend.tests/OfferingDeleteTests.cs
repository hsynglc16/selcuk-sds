using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class OfferingDeleteTests
{
    private static OfferingsController Offerings(OrgFixture f, int userId)
    {
        var user = new FakeCurrentUser(userId);
        var audit = new AuditLogger(f.Db, user);
        return new OfferingsController(f.Db, new AccessScopeService(f.Db, user), user, audit,
            new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
            new OutcomeSetService(f.Db, audit, user), NullLogger<OfferingsController>.Instance);
    }

    private static System.Reflection.MethodInfo DeleteAction() =>
        FilterHarness.ScopedActions().Single(m => m.DeclaringType!.Name == nameof(OfferingsController) && m.Name == nameof(OfferingsController.Delete));

    /// <summary>A BM course opened in the active term by mistake: a responsible but no exams.</summary>
    private static async Task<int> MistakenOfferingAsync(OrgFixture f)
    {
        var course = new Course { DepartmentId = f.BmId, CourseCode = "YANLIS101", CourseName = "Yanlış Açılan Ders" };
        f.Db.Courses.Add(course);
        await f.Db.SaveChangesAsync();
        var offering = new CourseOffering { CourseId = course.Id, TermId = f.ActiveTermId };
        f.Db.CourseOfferings.Add(offering);
        await f.Db.SaveChangesAsync();
        f.Db.OfferingStaff.Add(new OfferingStaff
        {
            OfferingId = offering.Id, UserId = f.ResponsibleId, Role = StaffRole.Responsible, AssignedById = f.HeadBmId, AssignedAt = DateTime.UtcNow
        });
        await f.Db.SaveChangesAsync();
        return offering.Id;
    }

    [Fact]
    public async Task Department_head_deletes_an_offering_without_exams_and_keeps_the_course()
    {
        var f = await OrgFixture.CreateAsync();
        var offeringId = await MistakenOfferingAsync(f);

        var result = await Offerings(f, f.HeadBmId).Delete(offeringId, default);

        Assert.IsType<NoContentResult>(result);
        Assert.False(await f.Db.CourseOfferings.AnyAsync(o => o.Id == offeringId));
        Assert.False(await f.Db.OfferingStaff.AnyAsync(s => s.OfferingId == offeringId));
        Assert.True(await f.Db.Courses.AnyAsync(c => c.CourseCode == "YANLIS101"));
        Assert.True(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.OfferingDeleted && a.EntityId == offeringId.ToString()));
    }

    [Fact]
    public async Task Offering_with_exams_is_not_deleted()
    {
        var f = await OrgFixture.CreateAsync();

        var result = await Offerings(f, f.HeadBmId).Delete(f.ActiveOfferingId, default);

        Assert.Equal(409, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.True(await f.Db.CourseOfferings.AnyAsync(o => o.Id == f.ActiveOfferingId));
    }

    [Fact]
    public async Task Only_head_may_delete_and_only_in_a_writable_term()
    {
        var f = await OrgFixture.CreateAsync();
        var offeringId = await MistakenOfferingAsync(f);
        var action = DeleteAction();

        Assert.Null(await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.HeadBmId)), action, offeringId));
        // Dekanlık sees the offering but ders açılışı is a Bölüm Paneli task: 403.
        Assert.Equal(403, FilterHarness.StatusOf(
            await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.DeanId)), action, offeringId)));
        Assert.Equal(403, FilterHarness.StatusOf(
            await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.ResponsibleId)), action, offeringId)));
        // A closed term is refused by the filter with its term-status conflict.
        Assert.Equal(409, FilterHarness.StatusOf(
            await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.HeadBmId)), action, f.ClosedOfferingId)));
    }
}
