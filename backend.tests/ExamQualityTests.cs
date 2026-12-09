using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Optical blank/double marks, suspicious-match approval and answer-key rows (yönerge §3, §8.4).</summary>
public class ExamQualityTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly MatchingService _matching;
    private readonly ScoringService _scoring;

    public ExamQualityTests()
    {
        _matching = new MatchingService(_db, NullLogger<MatchingService>.Instance);
        _scoring = new ScoringService(_db, new FileParsingService(), NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("AB*D ", 1, MarkKind.Option, "A")]
    [InlineData("AB*D ", 3, MarkKind.MultiMark, "")]
    [InlineData("AB*D ", 5, MarkKind.Blank, "")]
    [InlineData("AB*D ", 9, MarkKind.Blank, "")]
    [InlineData("abXde", 3, MarkKind.MultiMark, "")]
    [InlineData("abXde", 2, MarkKind.Option, "B")]
    public void Classify_recognizes_blank_double_and_valid_marks(string raw, int qNo, MarkKind kind, string option)
    {
        var (k, o) = OpticalMarks.Classify(raw, qNo);
        Assert.Equal(kind, k);
        Assert.Equal(option, o);
    }

    [Theory]
    [InlineData("000000000", "", true)]
    [InlineData("", "", true)]
    [InlineData("000000000", "ZEYNEP ÖZTÜRK", false)]
    [InlineData("202100001", "", false)]
    public void IsAnswerKeyRow_detects_key_rows(string no, string name, bool expected) =>
        Assert.Equal(expected, OpticalMarks.IsAnswerKeyRow(no, name));

    [Fact]
    public void Analysis_counts_correct_wrong_blank_and_double_marks_per_question()
    {
        var exam = new Exam { Id = 1, QuestionCount = 2, MaxScore = 100m };
        var questions = new List<ExamQuestion>
        {
            new() { BookletType = "A", QuestionNumber = 1, PointValue = 50m, CorrectOptions = "A" },
            new() { BookletType = "A", QuestionNumber = 2, PointValue = 50m, CorrectOptions = "B,C" }
        };
        var students = Enumerable.Range(1, 4).Select(i => new ExamStudent { Id = i, StudentNumber = $"S{i}" }).ToList();
        var answers = new[] { "AB", "*C", " *", "BD" };
        var opticals = answers.Select((a, i) => new OpticalRecord
        {
            Id = 100 + i, RawAnswers = a, BookletType = "A", MatchedExamStudentId = i + 1, MatchType = MatchType.Exact
        }).ToList();

        ScoringService.RecalculateScoresInMemory(exam, students, opticals, questions);
        Assert.Equal([100m, 50m, 0m, 0m], students.Select(s => s.RawScore!.Value));

        var report = ScoringService.BuildExamAnalysis(exam, students, opticals, questions, []);
        var q1 = report.Questions[0];
        Assert.Equal((1, 1, 1, 1), (q1.CorrectCount, q1.IncorrectCount, q1.EmptyCount, q1.MultiMarkCount));
        var q2 = report.Questions[1];
        Assert.Equal((2, 1, 0, 1), (q2.CorrectCount, q2.IncorrectCount, q2.EmptyCount, q2.MultiMarkCount));
        Assert.Equal(50m, q2.AccuracyRate);
        Assert.Contains(q1.OptionDistribution, d => d.Option == "Çift" && d.Count == 1);

        var s2 = report.Students.Single(s => s.StudentId == 2);
        Assert.Equal(1, s2.MultiMarkCount);
        Assert.True(s2.Answers[0].IsMultiMark);
        Assert.Equal("Çift", s2.Answers[0].GivenAnswer);
    }

    private async Task<Exam> SeedExamAsync(params (string No, string Name, string Answers)[] opticalRows)
    {
        var exam = new Exam { OfferingId = 1, QuestionCount = 2, MaxScore = 100m, CurrentStep = 3 };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        _db.ExamStudents.AddRange(
            new ExamStudent { ExamId = exam.Id, StudentNumber = "202100001", FullName = "Ali Veli" },
            new ExamStudent { ExamId = exam.Id, StudentNumber = "202100009", FullName = "Ayşe Kaya" });
        _db.ExamQuestions.AddRange(
            new ExamQuestion { ExamId = exam.Id, BookletType = "A", QuestionNumber = 1, PointValue = 50m, CorrectOptions = "A" },
            new ExamQuestion { ExamId = exam.Id, BookletType = "A", QuestionNumber = 2, PointValue = 50m, CorrectOptions = "B" });
        _db.OpticalRecords.AddRange(opticalRows.Select(r => new OpticalRecord
        {
            ExamId = exam.Id, ParsedStudentNumber = r.No, ParsedName = r.Name, RawAnswers = r.Answers, BookletType = "A",
            RawLine = r.No
        }));
        await _db.SaveChangesAsync();
        return exam;
    }

    [Fact]
    public async Task Suspicious_match_is_pending_excluded_from_scoring_and_blocks_completion_until_approved()
    {
        var exam = await SeedExamAsync(
            ("000000000", "", "AB"),            // answer-key row
            ("202100001", "ALI VELI", "AB"),    // exact
            ("302100009", "YANLIS", "AB"));     // number off by one → suspicious

        var summary = (await _matching.RunAutomaticMatchAsync(exam.Id)).Value!;
        Assert.Equal(1, summary.ExactMatchCount);
        Assert.Equal(1, summary.PendingMatchCount);
        Assert.Equal(0, summary.UnmatchedOpticalCount); // key row is not an unmatched student row
        Assert.Equal(1, summary.AnswerKeyRowCount);
        Assert.Contains(summary.OpticalRecords, r => r.IsAnswerKeyRow && r.MatchedExamStudentId is null);

        var scores = (await _scoring.CalculateScoresAsync(exam.Id)).Value!;
        Assert.Null(scores.Students.Single(s => s.StudentNumber == "202100009").RawScore);
        Assert.Equal(100m, scores.Students.Single(s => s.StudentNumber == "202100001").RawScore);

        var blocked = await _scoring.CompleteExamAsync(exam.Id, new CompleteExamRequest());
        Assert.False(blocked.IsSuccess);
        Assert.Equal(ScoringService.PendingMatchesMessage, blocked.Error);

        var pendingId = summary.OpticalRecords.Single(r => r.MatchType == MatchType.FuzzyPending).Id;
        var approved = await _matching.ConfirmMatchesAsync(exam.Id, new ConfirmMatchesRequest { ApproveIds = [pendingId] });
        Assert.Equal(1, approved.Value!.FuzzyMatchCount);
        Assert.Equal(0, approved.Value.PendingMatchCount);

        scores = (await _scoring.CalculateScoresAsync(exam.Id)).Value!;
        Assert.Equal(100m, scores.Students.Single(s => s.StudentNumber == "202100009").RawScore);
    }

    [Fact]
    public async Task Rejecting_a_suspicious_match_leaves_the_record_unmatched()
    {
        var exam = await SeedExamAsync(("302100009", "YANLIS", "AB"));
        var summary = (await _matching.RunAutomaticMatchAsync(exam.Id)).Value!;
        var pendingId = summary.OpticalRecords.Single().Id;

        var rejected = (await _matching.ConfirmMatchesAsync(exam.Id, new ConfirmMatchesRequest { RejectIds = [pendingId] })).Value!;

        Assert.Equal(MatchType.Unmatched, rejected.OpticalRecords.Single().MatchType);
        Assert.Null(rejected.OpticalRecords.Single().MatchedExamStudentId);
        Assert.Equal(1, rejected.UnmatchedOpticalCount);
    }

    [Fact]
    public async Task Answer_key_row_cannot_be_matched_manually()
    {
        var exam = await SeedExamAsync(("000000000", "", "AB"));
        var keyRow = await _db.OpticalRecords.SingleAsync();
        var student = await _db.ExamStudents.FirstAsync();

        var result = await _matching.ApplyManualMatchAsync(exam.Id, new ManualMatchRequest
        {
            OpticalRecordId = keyRow.Id, ExamStudentId = student.Id
        });

        Assert.False(result.IsSuccess);
    }
}
