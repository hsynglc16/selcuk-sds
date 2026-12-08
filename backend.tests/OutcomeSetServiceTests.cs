using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class OutcomeSetServiceTests
{
    private static OutcomeSetService Service(OrgFixture f, int actorId) =>
        new(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private static async Task<(int courseId, int draftOfferingId)> AddDraftOfferingAsync(OrgFixture f)
    {
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var draft = new AcademicTerm
        {
            FacultyId = f.FacultyId, AcademicYear = "2027-2028", Season = TermSeason.Fall, Status = TermStatus.Draft,
            StartDate = new DateOnly(2027, 9, 1), EndDate = new DateOnly(2028, 1, 31)
        };
        f.Db.AcademicTerms.Add(draft);
        await f.Db.SaveChangesAsync();
        var offering = new CourseOffering { CourseId = course.Id, TermId = draft.Id };
        f.Db.CourseOfferings.Add(offering);
        await f.Db.SaveChangesAsync();
        return (course.Id, offering.Id);
    }

    [Fact]
    public async Task New_version_moves_only_draft_offerings_and_keeps_old_rows()
    {
        var f = await OrgFixture.CreateAsync();
        var (courseId, draftId) = await AddDraftOfferingAsync(f);
        var service = Service(f, f.HeadBmId);
        var course = await f.Db.Courses.SingleAsync(c => c.Id == courseId);

        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Eski çıktı")], "ilk", null, default);
        await f.Db.SaveChangesAsync(); // v1.Id is assigned only after saving
        foreach (var o in f.Db.CourseOfferings.Where(o => o.CourseId == courseId)) o.LearningOutcomeSetId = v1.Id;
        await f.Db.SaveChangesAsync();

        var v2 = await service.CreateSetAsync(course, OutcomeSetSource.Bologna, [new("DÖÇ1", "Yeni çıktı"), new(null, "İkinci")], null, null, default);
        await f.Db.SaveChangesAsync();

        Assert.Equal(2, v2.VersionNo);
        Assert.Equal(["DÖÇ1", "DÖÇ2"], v2.Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Code));
        Assert.Equal(v2.Id, (await f.Db.CourseOfferings.FindAsync(draftId))!.LearningOutcomeSetId);
        foreach (var id in new[] { f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId })
            Assert.Equal(v1.Id, (await f.Db.CourseOfferings.FindAsync(id))!.LearningOutcomeSetId);
        Assert.Equal("Eski çıktı", (await f.Db.LearningOutcomes.SingleAsync(o => o.LearningOutcomeSetId == v1.Id)).Description);
        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.OutcomeSetCreated));
    }

    [Fact]
    public async Task Upgrade_active_offering_clears_its_exam_mappings_and_is_audited()
    {
        var f = await OrgFixture.CreateAsync();
        var service = Service(f, f.ResponsibleId);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Eski")], "ilk", null, default);
        await f.Db.SaveChangesAsync();
        var offering = await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId);
        offering!.LearningOutcomeSetId = v1.Id;
        f.Db.ExamOutcomeMappings.Add(new ExamOutcomeMapping { ExamId = f.ActiveExamId, LearningOutcomeId = v1.Outcomes.First().Id, MappedQuestionNumbersJson = "[1,2]" });
        await f.Db.SaveChangesAsync();
        await service.CreateSetAsync(course, OutcomeSetSource.Bologna, [new(null, "Yeni")], null, null, default);
        await f.Db.SaveChangesAsync();

        var result = await service.UpgradeOfferingAsync(f.ActiveOfferingId, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.VersionNo);
        Assert.Empty(f.Db.ExamOutcomeMappings.Where(m => m.ExamId == f.ActiveExamId));
        var log = await f.Db.AuditLogs.SingleAsync(a => a.Action == AuditActions.OfferingOutcomeSetUpgraded);
        Assert.Contains("[1,2]", log.OldValuesJson);
    }

    [Fact]
    public async Task Upgrade_without_newer_version_is_conflict()
    {
        var f = await OrgFixture.CreateAsync();
        var service = Service(f, f.ResponsibleId);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Tek")], "ilk", null, default);
        await f.Db.SaveChangesAsync();
        (await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId))!.LearningOutcomeSetId = v1.Id;
        await f.Db.SaveChangesAsync();

        var result = await service.UpgradeOfferingAsync(f.ActiveOfferingId, default);
        Assert.Equal("NO_NEWER_OUTCOME_SET", result.Code);
    }

    [Fact]
    public async Task Upgrade_closed_term_offering_is_locked_and_mappings_untouched()
    {
        var f = await OrgFixture.CreateAsync();
        var service = Service(f, f.ResponsibleId);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Eski")], "ilk", null, default);
        await f.Db.SaveChangesAsync();
        (await f.Db.CourseOfferings.FindAsync(f.ClosedOfferingId))!.LearningOutcomeSetId = v1.Id;
        f.Db.ExamOutcomeMappings.Add(new ExamOutcomeMapping { ExamId = f.ClosedExamId, LearningOutcomeId = v1.Outcomes.First().Id, MappedQuestionNumbersJson = "[3]" });
        await f.Db.SaveChangesAsync();
        await service.CreateSetAsync(course, OutcomeSetSource.Bologna, [new(null, "Yeni")], null, null, default);
        await f.Db.SaveChangesAsync();

        var result = await service.UpgradeOfferingAsync(f.ClosedOfferingId, default);

        Assert.Equal("TERM_LOCKED", result.Code);
        Assert.Equal(1, await f.Db.ExamOutcomeMappings.CountAsync(m => m.ExamId == f.ClosedExamId));
        Assert.Equal(v1.Id, (await f.Db.CourseOfferings.FindAsync(f.ClosedOfferingId))!.LearningOutcomeSetId);
        Assert.Equal(0, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.OfferingOutcomeSetUpgraded));
    }

    [Fact]
    public async Task Upgrade_unknown_offering_is_not_found()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Service(f, f.ResponsibleId).UpgradeOfferingAsync(99999, default);
        Assert.Equal(ServiceErrorType.NotFound, result.ErrorType);
    }
}
