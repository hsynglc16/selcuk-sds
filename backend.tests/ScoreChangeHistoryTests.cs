using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Yönerge §3 Not düzenleme / §6 / §8.7: every change has a reason, is stored and reflected in statistics.</summary>
public class ScoreChangeHistoryTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly ScoringService _scoring;
    private const int UserId = 7;

    public ScoreChangeHistoryTests()
    {
        var user = new FakeCurrentUser(UserId);
        _scoring = new ScoringService(_db, new FileParsingService(), NullLogger<ScoringService>.Instance,
            user, new AuditLogger(_db, user));
    }

    public void Dispose() => _db.Dispose();

    private async Task<(Exam Exam, ExamStudent A, ExamStudent B)> SeedAsync()
    {
        _db.Users.Add(new User { Id = UserId, FullName = "Dr. Test Hoca", Email = "t@x", PersonnelId = "P7" });
        var exam = new Exam { OfferingId = 1, QuestionCount = 1, MaxScore = 100m, EvaluationType = SelcukSDS.Api.Domain.EvaluationType.OpenEnded };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        var a = new ExamStudent { ExamId = exam.Id, StudentNumber = "1", FullName = "A", RawScore = 40m, FinalExamScore = 40m };
        var b = new ExamStudent { ExamId = exam.Id, StudentNumber = "2", FullName = "B", RawScore = 60m, FinalExamScore = 60m };
        _db.ExamStudents.AddRange(a, b);
        await _db.SaveChangesAsync();
        return (exam, a, b);
    }

    [Fact]
    public async Task Score_change_without_reason_is_rejected()
    {
        var (exam, a, _) = await SeedAsync();

        var result = await _scoring.UpdateStudentScoreAsync(exam.Id, a.Id, new UpdateStudentScoreRequest { ManualAdjustment = 5m });
        var bonus = await _scoring.ApplyBonusAsync(exam.Id, new BonusScoreRequest { BonusScore = 5m });

        Assert.Equal(ErrorCodes.ReasonRequired, result.Code);
        Assert.Equal(ErrorCodes.ReasonRequired, bonus.Code);
        Assert.Equal(0, await _db.ScoreChanges.CountAsync());
    }

    [Fact]
    public async Task Score_change_is_stored_with_old_new_user_reason_audited_and_changes_the_mean()
    {
        var (exam, a, _) = await SeedAsync();
        var before = ScoringService.BuildExamAnalysis(exam, await _db.ExamStudents.ToListAsync(), [], [], []);
        Assert.Equal(50m, before.AverageScore);

        var result = await _scoring.UpdateStudentScoreAsync(exam.Id, a.Id,
            new UpdateStudentScoreRequest { ManualAdjustment = 20m, Reason = "İtiraz: 3. soru yeniden okundu" });
        Assert.True(result.IsSuccess);
        Assert.Equal(60m, result.Value!.FinalExamScore);

        var history = (await _scoring.GetScoreChangesAsync(exam.Id, a.Id)).Value!;
        var final = history.Single(h => h.Field == "FinalExamScore");
        Assert.Equal((40m, 60m), (final.OldValue!.Value, final.NewValue!.Value));
        Assert.Equal("Dr. Test Hoca", final.ChangedBy);
        Assert.Equal("İtiraz: 3. soru yeniden okundu", final.Reason);
        Assert.Contains(history, h => h.Field == "ManualAdjustment" && h.NewValue == 20m);
        Assert.Single(await _db.AuditLogs.Where(l => l.Action == AuditActions.ScoreChanged).ToListAsync());

        var after = ScoringService.BuildExamAnalysis(exam, await _db.ExamStudents.AsNoTracking().ToListAsync(), [], [], []);
        Assert.Equal(60m, after.AverageScore);
    }

    [Fact]
    public async Task Revert_restores_the_last_change_and_is_logged_with_reason()
    {
        var (exam, a, b) = await SeedAsync();
        await _scoring.ApplyBonusAsync(exam.Id, new BonusScoreRequest { BonusScore = 10m, Reason = "Telafi" });
        await _scoring.UpdateStudentScoreAsync(exam.Id, a.Id, new UpdateStudentScoreRequest { FinalExamScore = 90m, Reason = "Hatalı giriş" });

        var noReason = await _scoring.RevertLastScoreChangeAsync(exam.Id, a.Id, " ");
        Assert.False(noReason.IsSuccess);

        var reverted = await _scoring.RevertLastScoreChangeAsync(exam.Id, a.Id, "Yanlış öğrenciye girilmişti");
        Assert.True(reverted.IsSuccess);
        Assert.Equal(50m, reverted.Value!.FinalExamScore);   // back to 40 + 10 bonus
        Assert.Equal(0m, reverted.Value.ManualAdjustment);

        var history = (await _scoring.GetScoreChangesAsync(exam.Id, a.Id)).Value!;
        Assert.Contains(history, h => h.IsRevert && h.Field == "FinalExamScore" && h.OldValue == 90m && h.NewValue == 50m
                                      && h.Reason == "Yanlış öğrenciye girilmişti");
        Assert.Equal(70m, (await _db.ExamStudents.FindAsync(b.Id))!.FinalExamScore); // other student untouched
        Assert.Single(await _db.AuditLogs.Where(l => l.Action == AuditActions.ScoreChangeReverted).ToListAsync());
    }
}
