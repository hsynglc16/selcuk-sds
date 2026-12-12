using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Reports;
using SelcukSDS.Tests.TestSupport;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>Hoca geri bildirimi madde 6, 10, 11: rapor akışı, genel değerlendirme ve örnek kağıtlar.</summary>
public class CourseReportWorkflowTests
{
    private sealed class NoAi : IAiGateway
    {
        public Task<GeminiResponse> GenerateAsync(AiCallInfo info, GeminiRequest request, CancellationToken ct) =>
            throw new AiNotConfiguredException();
    }

    private sealed class NoData : IAiExamDataSource
    {
        public Task<SelcukSDS.Api.Common.ServiceResult<IReadOnlyList<AiOutcome>>> GetOutcomesAsync(int examId, CancellationToken ct) => throw new NotSupportedException();
        public Task<SelcukSDS.Api.Common.ServiceResult<AiExamAggregates>> GetAggregatesAsync(int examId, CancellationToken ct) => throw new NotSupportedException();
    }

    private static CourseReportService Service(OrgFixture f, int userId)
    {
        var user = new FakeCurrentUser(userId);
        return new CourseReportService(f.Db, user, new AccessScopeService(f.Db, user), new AuditLogger(f.Db, user), new NoData(), new NoAi());
    }

    [Fact]
    public async Task Draft_is_hidden_from_head_then_submitted_then_revision_requested()
    {
        var f = await OrgFixture.CreateAsync();
        var exam = await f.Db.Exams.FirstAsync(e => e.Id == f.ActiveExamId);
        exam.IsCompleted = true;
        await f.Db.SaveChangesAsync();

        var instructor = Service(f, f.AssistantId);
        var head = Service(f, f.HeadBmId);

        // Submitting without a general evaluation is refused.
        var early = await instructor.SubmitAsync(f.ActiveOfferingId, f.ActiveExamId, new SubmitCourseReportRequest());
        Assert.False(early.IsSuccess);

        var saved = await instructor.UpdateAsync(f.ActiveOfferingId, f.ActiveExamId,
            new UpdateCourseReportRequest { GeneralEvaluation = "Sınıf genel olarak başarılı.", HighSampleCount = 3, MiddleSampleCount = 1, LowSampleCount = 2 });
        Assert.True(saved.IsSuccess);

        var headDraft = (await head.GetAsync(f.ActiveOfferingId, f.ActiveExamId)).Value!;
        Assert.Null(headDraft.GeneralEvaluation);
        Assert.False(headDraft.CanReview);
        Assert.Empty(await head.ListSubmittedAsync(null));

        var submitted = await instructor.SubmitAsync(f.ActiveOfferingId, f.ActiveExamId, new SubmitCourseReportRequest { Note = "İncelemenize sunarım." });
        Assert.Equal(ReportStatus.Submitted, submitted.Value!.Status);

        // Locked after submission.
        Assert.False((await instructor.UpdateAsync(f.ActiveOfferingId, f.ActiveExamId, new UpdateCourseReportRequest { GeneralEvaluation = "x" })).IsSuccess);

        var headView = (await head.GetAsync(f.ActiveOfferingId, f.ActiveExamId)).Value!;
        Assert.Equal("Sınıf genel olarak başarılı.", headView.GeneralEvaluation);
        Assert.True(headView.CanReview);
        Assert.Single(await head.ListSubmittedAsync(null));

        var revision = await head.RequestRevisionAsync(f.ActiveOfferingId, f.ActiveExamId, new RequestRevisionRequest { Note = "Örnek kağıt sayısını artırın." });
        Assert.Equal(ReportStatus.RevisionRequested, revision.Value!.Status);
        Assert.True((await instructor.UpdateAsync(f.ActiveOfferingId, f.ActiveExamId, new UpdateCourseReportRequest { GeneralEvaluation = "Güncellendi." })).IsSuccess);

        Assert.True(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.ExamReportSubmitted && a.ActorUserId == f.AssistantId));
        Assert.True(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.ExamReportRevisionRequested && a.ActorUserId == f.HeadBmId));
    }

    [Fact]
    public async Task Ai_unavailable_does_not_block_manual_evaluation()
    {
        var f = await OrgFixture.CreateAsync();
        var instructor = Service(f, f.ResponsibleId);
        await Assert.ThrowsAnyAsync<Exception>(() => instructor.GenerateAiDraftAsync(f.ActiveExamId));
        Assert.True((await instructor.UpdateAsync(f.ActiveOfferingId, f.ActiveExamId,
            new UpdateCourseReportRequest { GeneralEvaluation = "Kendi değerlendirmem." })).IsSuccess);
    }

    private static StudentExamDetailDto S(int id, decimal score) =>
        new(id, $"2110{id:D4}", $"Öğrenci {id}", "A", MatchType.Exact, 0, 0, 0, score, 0, 0, 0, score, []);

    [Fact]
    public void Samples_pick_requested_counts_per_group_without_overlap()
    {
        var students = Enumerable.Range(1, 10).Select(i => S(i, i * 10m)).Append(S(99, -1m)).ToList();
        var picked = SampleSelector.Select(students, high: 3, middle: 2, low: 2);

        Assert.Equal([100m, 90m, 80m], picked.Where(p => p.Group == AchievementGroup.High).Select(p => p.Student.FinalExamScore));
        Assert.Equal([20m, 10m], picked.Where(p => p.Group == AchievementGroup.Low).Select(p => p.Student.FinalExamScore));
        Assert.Equal(2, picked.Count(p => p.Group == AchievementGroup.Middle));
        Assert.All(picked.Where(p => p.Group == AchievementGroup.Middle), p => Assert.InRange(p.Student.FinalExamScore, 50m, 60m));
        Assert.Equal(picked.Count, picked.Select(p => p.Student.StudentId).Distinct().Count());
        Assert.DoesNotContain(picked, p => p.Student.FinalExamScore < 0);
        Assert.Equal("21******01", SampleSelector.MaskNumber("2110000001"));
    }
}
