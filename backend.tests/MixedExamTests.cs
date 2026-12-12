using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

/// <summary>Karma sınav: çoktan seçmeli sorular optikten, klasik sorular "Soru N" sütunlarından puanlanır.</summary>
public class MixedExamTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ScoringService _scoring;

    public MixedExamTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-mixed-{Guid.NewGuid()}").Options);
        _scoring = new ScoringService(_db, new FileParsingService(), NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private static string Optical(string no, string name, string answers) =>
        $"{no.PadRight(9)[..9]}V{name.PadRight(30)[..30]}A{answers}";

    private static MemoryStream ClassList(params (string No, string Name, decimal? Q4, decimal? Q5)[] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Liste");
        ws.Cell(1, 1).Value = "Öğrenci No";
        ws.Cell(1, 2).Value = "Ad Soyad";
        ws.Cell(1, 3).Value = "Soru 4";
        ws.Cell(1, 4).Value = "Soru 5";
        for (var i = 0; i < rows.Length; i++)
        {
            ws.Cell(i + 2, 1).Value = rows[i].No;
            ws.Cell(i + 2, 2).Value = rows[i].Name;
            if (rows[i].Q4 is { } a) ws.Cell(i + 2, 3).Value = a;
            if (rows[i].Q5 is { } b) ws.Cell(i + 2, 4).Value = b;
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private async Task<Exam> MixedExamAsync()
    {
        await DbSeeder.SeedAsync(_db, new BCryptPasswordHasher(workFactor: 4), NullLogger.Instance,
            new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var exam = new Exam
        {
            OfferingId = (await _db.CourseOfferings.FirstAsync()).Id,
            ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.Mixed,
            MaxScore = 100m,
            QuestionCount = 5,
            BookletCount = 1,
            DistributePointsDynamically = true,
            CurrentStep = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        return exam;
    }

    private static SaveAnswerKeyRequest Key(bool allOpen = false) => new()
    {
        MaxScore = 100m,
        QuestionCount = 5,
        BookletCount = 1,
        DistributePointsDynamically = true,
        Booklets =
        [
            new BookletAnswerKeyInput
            {
                BookletType = "A",
                Questions =
                [
                    new ExamQuestionInput { QuestionNumber = 1, CorrectOptions = "A", IsOpenEnded = allOpen },
                    new ExamQuestionInput { QuestionNumber = 2, CorrectOptions = "B", IsOpenEnded = allOpen },
                    new ExamQuestionInput { QuestionNumber = 3, CorrectOptions = "C", IsOpenEnded = allOpen },
                    new ExamQuestionInput { QuestionNumber = 4, IsOpenEnded = true },
                    new ExamQuestionInput { QuestionNumber = 5, IsOpenEnded = true }
                ]
            }
        ]
    };

    [Fact]
    public async Task Mixed_exam_adds_optical_points_and_clamped_classic_points()
    {
        var exam = await MixedExamAsync();
        using var list = ClassList(("202100001", "Ayşe Örnek", 15m, 20m), ("202100002", "Mehmet Deneme", 5m, 25m));
        using var optical = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n",
            Optical("202100001", "AYSE ORNEK", "ABC"), Optical("202100002", "MEHMET DENEME", "AXX"))));

        var upload = await _scoring.UploadFilesAsync(exam.Id, list, optical);
        Assert.True(upload.IsSuccess, upload.Error);
        Assert.Equal(5, (await _db.Exams.SingleAsync(e => e.Id == exam.Id)).QuestionCount);

        var key = await _scoring.SaveAnswerKeyAsync(exam.Id, Key());
        Assert.True(key.IsSuccess, key.Error);
        Assert.Equal(2, key.Value!.Questions.Count(q => q.IsOpenEnded));
        Assert.All(key.Value.Questions.Where(q => q.IsOpenEnded), q => Assert.Equal(string.Empty, q.CorrectOptions));

        // 25 > 20: klasik puan soru puanını aşıyor, hesaplama satır/soru belirtilerek reddedilir.
        var rejected = await _scoring.CalculateScoresAsync(exam.Id);
        Assert.False(rejected.IsSuccess);
        Assert.Contains("202100002 – Soru 5: 25", rejected.Error);

        using var fixedList = ClassList(("202100001", "Ayşe Örnek", 15m, 20m), ("202100002", "Mehmet Deneme", 5m, 20m));
        Assert.True((await _scoring.UploadFilesAsync(exam.Id, fixedList, null)).IsSuccess);
        var scores = await _scoring.CalculateScoresAsync(exam.Id);
        Assert.True(scores.IsSuccess, scores.Error);
        var byNo = await _db.ExamStudents.Where(s => s.ExamId == exam.Id).ToDictionaryAsync(s => s.StudentNumber);
        Assert.Equal(95m, byNo["202100001"].RawScore); // 3×20 + 15 + 20
        Assert.Equal(45m, byNo["202100002"].RawScore); // 20 + 5 + 20

        var analysis = await _scoring.GetExamAnalysisAsync(exam.Id);
        Assert.True(analysis.IsSuccess, analysis.Error);
        var q4 = analysis.Value!.Questions.Single(q => q.QuestionNumber == 4);
        Assert.Equal(1, q4.CorrectCount);   // 15/20 ≥ yarısı
        Assert.Equal(1, q4.IncorrectCount); // 5/20 < yarısı
    }

    [Fact]
    public async Task Mixed_exam_needs_at_least_one_multiple_choice_question()
    {
        var exam = await MixedExamAsync();
        var key = await _scoring.SaveAnswerKeyAsync(exam.Id, Key(allOpen: true));
        Assert.False(key.IsSuccess);
        Assert.Contains("en az bir çoktan seçmeli", key.Error);
    }
}

/// <summary>QA bulguları: optikten soru sayısı ve "CEVAP ANAHTARI" satırı.</summary>
public class OpticalQuestionCountTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ScoringService _scoring;

    public OpticalQuestionCountTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-optcount-{Guid.NewGuid()}").Options);
        _scoring = new ScoringService(_db, new FileParsingService(), NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("000000000", "CEVAP ANAHTARI", true)]
    [InlineData("000000000", "", true)]
    [InlineData("", "", true)]
    [InlineData("", "CEVAP ANAHTARI", true)]
    [InlineData("202100001", "CEVAP ANAHTARI", false)]
    [InlineData("202100001", "AHMET", false)]
    [InlineData("", "AHMET", false)]
    public void Answer_key_row_is_recognised(string no, string name, bool expected) =>
        Assert.Equal(expected, OpticalMarks.IsAnswerKeyRow(no, name));

    [Fact]
    public async Task Upload_takes_question_count_from_the_answer_key_row()
    {
        await DbSeeder.SeedAsync(_db, new BCryptPasswordHasher(workFactor: 4), NullLogger.Instance,
            new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var exam = new Exam
        {
            OfferingId = (await _db.CourseOfferings.FirstAsync()).Id, ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.MultipleChoice, MaxScore = 100m, QuestionCount = 25, BookletCount = 1, CurrentStep = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();

        static string Line(string no, string name, string answers) => $"{no.PadRight(9)[..9]}V{name.PadRight(30)[..30]}A{answers}";
        using var optical = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n",
            Line("000000000", "CEVAP ANAHTARI", "ABCDEABCDEABCDEABCDE"),
            Line("202100001", "AYSE ORNEK", "ABCDEABCDEABCDEABC  "))));

        var result = await _scoring.UploadFilesAsync(exam.Id, null, optical);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(20, result.Value!.DetectedQuestionCount);
        Assert.Equal(20, (await _db.Exams.SingleAsync(e => e.Id == exam.Id)).QuestionCount);
    }
}
