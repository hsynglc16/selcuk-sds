using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

/// <summary>Classic (open-ended) exam lists with "Soru 1..N" and "Toplam" columns.</summary>
public class ClassicExamQuestionScoresTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly FileParsingService _parser = new();
    private readonly ScoringService _scoring;

    public ClassicExamQuestionScoresTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-classic-{Guid.NewGuid()}").Options);
        _scoring = new ScoringService(_db, _parser, NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Öğrenci No | Ad Soyad | Soru 1..5 | Toplam; null points = empty cell.</summary>
    private static MemoryStream Workbook(IEnumerable<(string No, string Name, decimal?[] Points, decimal? Total)> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Klasik");
        ws.Cell(1, 1).Value = "Öğrenci No";
        ws.Cell(1, 2).Value = "Ad Soyad";
        for (var q = 1; q <= 5; q++) ws.Cell(1, 2 + q).Value = $"Soru {q}";
        ws.Cell(1, 8).Value = "Toplam";

        var r = 2;
        foreach (var (no, name, points, total) in rows)
        {
            ws.Cell(r, 1).Value = no;
            ws.Cell(r, 2).Value = name;
            for (var q = 0; q < points.Length; q++)
            {
                if (points[q] is { } p) ws.Cell(r, 3 + q).Value = p;
            }

            if (total is { } t) ws.Cell(r, 8).Value = t;
            r++;
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Theory]
    [InlineData("SORU1", 1)]
    [InlineData("S12", 12)]
    [InlineData("Q3", 3)]
    [InlineData("4SORU", 4)]
    [InlineData("SORU2PUAN", 2)]
    public void Recognises_question_headers(string normalized, int expected)
    {
        Assert.True(FileParsingService.TryQuestionHeader(normalized, out var n));
        Assert.Equal(expected, n);
    }

    [Theory]
    [InlineData("SOYAD")]
    [InlineData("TOPLAM")]
    [InlineData("SORU")]
    [InlineData("NO")]
    public void Other_headers_are_not_questions(string normalized) =>
        Assert.False(FileParsingService.TryQuestionHeader(normalized, out _));

    [Fact]
    public void Parser_reads_points_per_question_and_the_total()
    {
        using var file = Workbook(
        [
            ("202100001", "Ayşe Örnek", [18m, 15m, 20m, 12m, 20m], 85m),
            ("202100002", "Mehmet Deneme", [10m, null, 5m, 0m, 5m], 20m),
            ("202100003", "Can Gelmedi", [null, null, null, null, null], -1m)
        ]);

        var rows = _parser.ParseClassListExcel(file).ToDictionary(r => r.StudentNumber);

        Assert.Equal(85m, rows["202100001"].InitialScore);
        Assert.Equal([18m, 15m, 20m, 12m, 20m], rows["202100001"].QuestionScores!.OrderBy(kv => kv.Key).Select(kv => kv.Value));
        Assert.Equal(0m, rows["202100002"].QuestionScores![2]); // empty cell = 0 points
        Assert.Equal(-1m, rows["202100003"].InitialScore);
        Assert.Null(rows["202100003"].QuestionScores); // absent: no per-question points
    }

    private async Task<Exam> ClassicExamAsync()
    {
        var hasher = new BCryptPasswordHasher(workFactor: 4);
        await DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var offering = await _db.CourseOfferings.FirstAsync();
        var exam = new Exam
        {
            OfferingId = offering.Id,
            ExamType = ExamType.Final,
            EvaluationType = EvaluationType.OpenEnded,
            MaxScore = 100m,
            QuestionCount = 25,
            CurrentStep = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        return exam;
    }

    [Fact]
    public async Task Upload_sets_question_count_stores_points_and_reports_a_wrong_total()
    {
        var exam = await ClassicExamAsync();
        using var file = Workbook(
        [
            ("202100001", "Ayşe Örnek", [18m, 15m, 20m, 12m, 20m], 85m),
            ("202100002", "Mehmet Deneme", [10m, 10m, 5m, 0m, 5m], 99m), // total typed wrong: 30 is right
            ("202100003", "Can Gelmedi", [null, null, null, null, null], -1m)
        ]);

        var result = await _scoring.UploadFilesAsync(exam.Id, file, null);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(5, result.Value!.DetectedQuestionCount);
        Assert.Contains(result.Value.Warnings!, w => w.Contains("Toplam sütunu"));
        Assert.Equal(5, (await _db.Exams.SingleAsync(e => e.Id == exam.Id)).QuestionCount);

        var students = await _db.ExamStudents.Where(s => s.ExamId == exam.Id).ToDictionaryAsync(s => s.StudentNumber);
        Assert.Equal(85m, students["202100001"].RawScore);
        Assert.Equal(30m, students["202100002"].RawScore);
        Assert.Equal(-1m, students["202100003"].RawScore);
        Assert.Equal(18m, QuestionScoreMath.Parse(students["202100001"].QuestionScoresJson)[1]);
        Assert.Null(students["202100003"].QuestionScoresJson);
    }

    [Fact]
    public async Task Analysis_uses_the_real_points_of_each_question()
    {
        var exam = await ClassicExamAsync();
        using var file = Workbook(
        [
            ("202100001", "Ayşe Örnek", [18m, 15m, 20m, 2m, 20m], 75m),
            ("202100002", "Mehmet Deneme", [20m, 4m, 6m, 0m, 20m], 50m)
        ]);
        Assert.True((await _scoring.UploadFilesAsync(exam.Id, file, null)).IsSuccess);

        var analysis = (await _scoring.GetExamAnalysisAsync(exam.Id, studentNumber: "202100001")).Value!;

        var answers = analysis.SelectedStudent!.Answers.ToDictionary(a => a.QuestionNumber);
        Assert.Equal(5, answers.Count);
        Assert.Equal((18m, 20m, true), (answers[1].EarnedPoints, answers[1].MaxPoints, answers[1].IsCorrect));
        Assert.Equal((2m, false), (answers[4].EarnedPoints, answers[4].IsCorrect));

        // Question 4: nobody reached half of its 20 points; question 1: both did.
        var questions = analysis.Questions.ToDictionary(q => q.QuestionNumber);
        Assert.Equal(0m, questions[4].AccuracyRate);
        Assert.Equal(100m, questions[1].AccuracyRate);
    }
}
