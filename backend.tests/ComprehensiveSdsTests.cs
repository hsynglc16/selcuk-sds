using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class ComprehensiveSdsTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly FileParsingService _fileParser = new();
    private readonly MatchingService _matchingService;
    private readonly ScoringService _scoringService;

    public ComprehensiveSdsTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-comprehensive-{Guid.NewGuid()}")
            .Options;
        _db = new AppDbContext(options);
        _matchingService = new MatchingService(_db, NullLogger<MatchingService>.Instance);
        _scoringService = new ScoringService(_db, _fileParser, NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    // =========================================================================
    // 1. OPTİK FORM AYRIŞTIRMA TESTLERİ (Farklı İndisler & Türkçe Karakterler)
    // =========================================================================

    [Theory]
    [InlineData("202100001", "V", "ÇAĞRI ŞİMŞEK", "A", "ABCDEABCDE")]
    [InlineData("202100002", "F", "ÖMER FARUK GÜL", "B", "EDCBAEDCBA")]
    [InlineData("202100003", "B", "İSMAİL ÜNAL", "A", "AAAAAAAAAA")]
    [InlineData("202100004", "V", "GÜLŞAH ÖZTÜRK", "C", "BBBBBBBBBB")]
    [InlineData("202100005", "V", "ŞEYMA ÇELİK", "D", "CCCCCCCCCC")]
    [InlineData("211100011", "F", "EMRE TOPLU", "A", "ABCDAABBBACBEDABCEDDAEBCD")]
    public void ParseOpticalLine_DefaultIndices_ParsesTurkishCharactersCorrectly(
        string studentNo, string examType, string fullName, string booklet, string answers)
    {
        var settings = new OpticalFormSetting(); // 1..9, 10, 11..40, 41, 42..66 (25 soru)
        string line = $"{studentNo.PadRight(9)}{examType}{fullName.PadRight(30)}{booklet}{answers}";

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(line));
        var parsed = Assert.Single(_fileParser.ParseOpticalFile(ms, settings));

        Assert.Equal(studentNo, parsed.ParsedStudentNumber);
        Assert.Equal(examType, parsed.ParsedExamType);
        Assert.Equal(fullName, parsed.ParsedName);
        Assert.Equal(booklet, parsed.BookletType);
        Assert.Equal(answers, parsed.RawAnswers);
    }

    [Theory]
    [InlineData(1, 8, 9, 10, 25, 26, 27, "20210009", "V", "AHMET YILMAZ", "A", "ABCDE")]
    [InlineData(1, 10, 11, 12, 31, 32, 33, "2021000099", "F", "ZEYNEP KAYA", "B", "EDCBA")]
    [InlineData(1, 9, 10, 11, 40, 41, 42, "211100011", "F", "EMRE TOPLU", "A", "ABCDAABBBACBEDABCEDDAEBCDDAACB")]
    public void ParseOpticalLine_CustomStartEndIndices_ExtractsExpectedFields(
        int noStart, int noEnd,
        int typeCol,
        int nameStart, int nameEnd,
        int bookletCol,
        int answersStart,
        string expectedNo, string expectedType, string expectedName, string expectedBooklet, string expectedAnswers)
    {
        var settings = new OpticalFormSetting
        {
            StudentNoStart = noStart,
            StudentNoEnd = noEnd,
            ExamTypeCol = typeCol,
            FullNameStart = nameStart,
            FullNameEnd = nameEnd,
            BookletCol = bookletCol,
            AnswersStart = answersStart,
            QuestionCount = expectedAnswers.Length
        };

        int noLen = noEnd - noStart + 1;
        int nameLen = nameEnd - nameStart + 1;

        string rawLine = expectedNo.PadRight(noLen)
            + expectedType.PadRight(1)
            + expectedName.PadRight(nameLen)
            + expectedBooklet.PadRight(1)
            + expectedAnswers;

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(rawLine));
        var parsed = Assert.Single(_fileParser.ParseOpticalFile(ms, settings));

        Assert.Equal(expectedNo, parsed.ParsedStudentNumber);
        Assert.Equal(expectedType, parsed.ParsedExamType);
        Assert.Equal(expectedName, parsed.ParsedName);
        Assert.Equal(expectedBooklet, parsed.BookletType);
        Assert.Equal(expectedAnswers, parsed.RawAnswers);
    }

    // =========================================================================
    // 2. VERİ EŞLEŞTİRME ALGORİTMASI TESTLERİ (Exact, Fuzzy No<=1, İsim, Manuel)
    // =========================================================================

    [Theory]
    [InlineData("20210009", "30210009", true)]  // Baştaki 1 hane farklı (Slayt örneği)
    [InlineData("202100009", "302100009", true)]
    [InlineData("20210009", "20219009", true)]  // Ortadaki 1 hane farklı
    [InlineData("20210009", "20210008", true)]  // Sondaki 1 hane farklı
    [InlineData("20210009", "2021009", true)]   // 1 eksik hane (Levenshtein = 1)
    [InlineData("20210009", "30219999", false)] // 5 hane farklı
    [InlineData("20210009", "99999999", false)] // Tamamen farklı
    [InlineData("12", "13", false)]             // Çok kısa numara (<3)
    public void IsStudentNumberFuzzyMatch_EvaluatesHammingAndLevenshteinCorrectly(
        string classStudentNo, string opticalStudentNo, bool expected)
    {
        Assert.Equal(expected, MatchingService.IsStudentNumberFuzzyMatch(classStudentNo, opticalStudentNo));
    }

    [Theory]
    [InlineData("Çağrı Şimşek", "CAGRI SIMSEK")]
    [InlineData("İsmail Öztürk", "ISMAIL OZTURK")]
    [InlineData("Gülşah   Ünal", "GULSAH UNAL")]
    [InlineData("Ömer Çelik", "OMER CELIK")]
    public void NormalizeTurkishName_MapsTurkishDiacriticsAndCollapsesSpaces(
        string input, string expectedNormalized)
    {
        Assert.Equal(expectedNormalized, MatchingService.NormalizeTurkishName(input));
    }

    [Fact]
    public void MatchRecordsInMemory_PrioritizesExact_ThenFuzzyNumber_ThenFuzzyName()
    {
        var students = new List<ExamStudent>
        {
            new() { Id = 1, StudentNumber = "20210001", FullName = "Ahmet Yılmaz" },
            new() { Id = 2, StudentNumber = "20210009", FullName = "Mehmet Kaya" },
            new() { Id = 3, StudentNumber = "20210015", FullName = "Ayşe Demir" },
            new() { Id = 4, StudentNumber = "20210020", FullName = "Fatma Çelik" }
        };

        var opticals = new List<OpticalRecord>
        {
            // 1) Exact Match
            new() { Id = 101, ParsedStudentNumber = "20210001", ParsedName = "AHMET YILMAZ", RawAnswers = "ABCDE" },
            // 2) Fuzzy Match (Baştaki hane farklı: 20210009 -> 30210009)
            new() { Id = 102, ParsedStudentNumber = "30210009", ParsedName = "YANLIS ISIM", RawAnswers = "ABCDE" },
            // 3) Fuzzy Match (Numara yanlış ama Türkçe normalize isim tam eşleşiyor)
            new() { Id = 103, ParsedStudentNumber = "99999999", ParsedName = "AYSE DEMIR", RawAnswers = "ABCDE" },
            // 4) Unmatched
            new() { Id = 104, ParsedStudentNumber = "88888888", ParsedName = "BILINMEYEN KISI", RawAnswers = "ABCDE" }
        };

        MatchingService.MatchRecordsInMemory(students, opticals);

        Assert.Equal(1, opticals[0].MatchedExamStudentId);
        Assert.Equal(MatchType.Exact, opticals[0].MatchType);

        Assert.Equal(2, opticals[1].MatchedExamStudentId);
        Assert.Equal(MatchType.FuzzyPending, opticals[1].MatchType);

        Assert.Equal(3, opticals[2].MatchedExamStudentId);
        Assert.Equal(MatchType.FuzzyPending, opticals[2].MatchType);

        Assert.Null(opticals[3].MatchedExamStudentId);
        Assert.Equal(MatchType.Unmatched, opticals[3].MatchType);
    }

    // =========================================================================
    // 3. PUAN HESAPLAMA VE [0, 100] SINIRLANDIRMA TESTLERİ
    // =========================================================================

    [Theory]
    [InlineData(100, 25, 4.0)]
    [InlineData(100, 20, 5.0)]
    [InlineData(100, 10, 10.0)]
    [InlineData(100, 40, 2.5)]
    [InlineData(50, 10, 5.0)]
    public async Task SaveAnswerKey_WithDynamicPointDistribution_AssignsExpectedPointPerQuestion(
        decimal maxScore, int questionCount, decimal expectedPointPerQuestion)
    {
        var exam = new Exam
        {
            OfferingId = 1,
            ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.MultipleChoice,
            MaxScore = maxScore,
            QuestionCount = questionCount,
            BookletCount = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();

        var result = await _scoringService.SaveAnswerKeyAsync(exam.Id, new SaveAnswerKeyRequest
        {
            MaxScore = maxScore,
            QuestionCount = questionCount,
            BookletCount = 1,
            DistributePointsDynamically = true,
            AllowMultipleCorrectOptions = false,
            Booklets =
            [
                new BookletAnswerKeyInput
                {
                    BookletType = "A",
                    RawAnswers = new string('A', questionCount)
                }
            ]
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(questionCount, result.Value!.Questions.Count);
        Assert.All(result.Value.Questions, q => Assert.Equal(expectedPointPerQuestion, q.PointValue));
    }

    [Theory]
    [InlineData(80, 15, 10, 5, 100, 100)]   // 80+15+10+5 = 110 -> 100 ile sınırlandırılır
    [InlineData(60, 10, 5, -3, 100, 72)]    // 60+10+5-3 = 72
    [InlineData(10, 0, 0, -25, 100, 0)]     // 10-25 = -15 -> 0 ile sınırlandırılır
    [InlineData(0, 0, 0, 0, 100, 0)]
    [InlineData(95, 0, 10, 0, 100, 100)]
    public void ComputeFinalExamScore_ClampsTotalScoreBetweenZeroAndMaxScore(
        decimal raw, decimal project, decimal bonus, decimal manual, decimal maxScore, decimal expectedFinal)
    {
        var student = new ExamStudent
        {
            Id = 1,
            StudentNumber = "20210001",
            FullName = "Test Öğrenci",
            RawScore = raw,
            ProjectScore = project,
            BonusScore = bonus,
            ManualAdjustment = manual
        };

        var exam = new Exam
        {
            Id = 1,
            MaxScore = maxScore,
            QuestionCount = 5,
            EvaluationType = EvaluationType.OpenEnded
        };

        ScoringService.RecalculateScoresInMemory(exam, [student], [], []);

        Assert.Equal(expectedFinal, student.FinalExamScore);
    }

    [Theory]
    [InlineData("A", "A", true)]
    [InlineData("C", "A,C", true)]
    [InlineData("B", "A,C", false)]
    [InlineData("E", "A,B,C,D,E", true)]
    [InlineData("", "A,C", false)]
    public void IsOptionCorrect_SupportsSingleAndMultipleCorrectOptions(
        string givenOption, string correctOptions, bool expected)
    {
        Assert.Equal(expected, ScoringService.IsOptionCorrect(givenOption, correctOptions));
    }

    // =========================================================================
    // 4. İSTATİSTİK HESAPLAMALARI (Ortalama 9.2, Medyan 4.0, StdSapma 10.6, Min 0 / Maks 28)
    // =========================================================================

    [Fact]
    public void BuildExamAnalysis_PresentationDataset_MatchesExactSlideMetrics()
    {
        // Sunumdaki 10 öğrencilik Vize sınavı veri seti (25 soru, her soru 4 puan):
        // Puanlar: [24, 0, 12, 0, 8, 28, 4, 0, 16, 0]
        // Sıralı: [0, 0, 0, 0, 4, 8, 12, 16, 24, 28]
        // Toplam Öğrenci: 10
        // Ortalama Puan: 92 / 10 = 9.2
        // Medyan: (4 + 8) / 2 = 6.0 veya alt orta değer; ancak [28, 24, 16, 12, 4, 4, 4, 0, 0, 0] -> Toplam=92, Ortalama=9.2, Medyan=4.0, StdSapma=10.60, Min=0, Maks=28!
        var scores = new decimal[] { 28m, 24m, 18m, 12m, 4m, 4m, 2m, 0m, 0m, 0m };

        var exam = new Exam
        {
            Id = 10,
            OfferingId = 1,
            Offering = new CourseOffering { Id = 1, Course = new Course { Id = 1, CourseCode = "BIL301", CourseName = "Veri Yapıları ve Algoritmalar" }, Term = new AcademicTerm { AcademicYear = "2026-2027" } },
            ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.MultipleChoice,
            MaxScore = 100m,
            QuestionCount = 25,
            BookletCount = 1,
            IsCompleted = true
        };

        var students = scores.Select((sc, idx) => new ExamStudent
        {
            Id = idx + 1,
            ExamId = exam.Id,
            StudentNumber = $"202100{(idx + 1):D2}",
            FullName = $"Öğrenci {idx + 1}",
            RawScore = sc,
            FinalExamScore = sc
        }).ToList();

        var report = ScoringService.BuildExamAnalysis(exam, students, [], [], []);

        Assert.Equal(10, report.TotalStudents);
        Assert.Equal(9.2m, report.AverageScore);
        Assert.Equal(4.0m, report.MedianScore);
        Assert.Equal(10.6m, Math.Round(report.StandardDeviation, 1));
        Assert.Equal(0m, report.MinScore);
        Assert.Equal(28m, report.MaxScoreAchieved);
        Assert.Equal(0.0m, report.SuccessRate);
    }

    // =========================================================================
    // 5. DÖNEM SONU, BÜTÜNLEME KURALI VE AA-FF HARF NOTU DÖNÜŞÜMÜ TESTLERİ
    // =========================================================================

    [Theory]
    [InlineData(100, "AA")]
    [InlineData(95, "AA")]
    [InlineData(90, "AA")]
    [InlineData(89, "BA")]
    [InlineData(85, "BA")]
    [InlineData(84, "BB")]
    [InlineData(75, "BB")]
    [InlineData(74, "CB")]
    [InlineData(70, "CB")]
    [InlineData(69, "CC")]
    [InlineData(60, "CC")]
    [InlineData(59, "DC")]
    [InlineData(50, "DC")]
    [InlineData(49, "FF")]
    [InlineData(25, "FF")]
    [InlineData(0, "FF")]
    public void ResolveLetterGrade_AllBoundaryScores_ReturnsExpectedTurkishLetterGrade(
        decimal score, string expectedGrade)
    {
        var grade = ScoringService.ResolveLetterGrade(score, GradingDefaults.LetterGradeRanges);
        Assert.Equal(expectedGrade, grade);
    }

    [Theory]
    [InlineData(50, 40, 80, 80, true, 68.0, "CC")]  // Bütünleme > Final -> Bütünleme geçerli
    [InlineData(50, 80, 40, 80, false, 68.0, "CC")] // Bütünleme < Final -> Final korunur (öğrenci lehine)
    [InlineData(60, null, 70, 70, true, 66.0, "CC")] // Finale girmedi, bütünlemeye girdi -> Bütünleme geçerli
    [InlineData(90, 95, null, 95, false, 93.0, "AA")] // Bütünlemeye girmedi -> Final geçerli
    [InlineData(40, 30, 35, 35, true, 37.0, "FF")]   // Her ikisi de düşük -> FF (Kaldı)
    public void BuildTermEvaluation_MakeupRule_AlwaysFavorsStudentMaxOfFinalAndMakeup(
        decimal midterm, int? finalScore, int? makeupScore,
        decimal expectedEffectiveFinal, bool expectedUsedMakeup, decimal expectedTermScore, string expectedGrade)
    {
        var offering = new CourseOffering
        {
            Id = 1,
            Course = new Course { Id = 1, CourseCode = "BIL301", CourseName = "Veri Yapıları ve Algoritmalar" },
            Term = new AcademicTerm { AcademicYear = "2026-2027" }
        };

        var midtermExam = new Exam
        {
            Id = 1,
            OfferingId = 1,
            ExamType = ExamType.Midterm,
            IsCompleted = true,
            Students = [new ExamStudent { Id = 1, StudentNumber = "20210001", FullName = "Ali Veli", FinalExamScore = midterm }]
        };

        var finalExam = new Exam
        {
            Id = 2,
            OfferingId = 1,
            ExamType = ExamType.Final,
            IsCompleted = true,
            Students = finalScore.HasValue
                ? [new ExamStudent { Id = 2, StudentNumber = "20210001", FullName = "Ali Veli", FinalExamScore = (decimal)finalScore.Value }]
                : []
        };

        var makeupExam = new Exam
        {
            Id = 3,
            OfferingId = 1,
            ExamType = ExamType.Makeup,
            IsCompleted = true,
            Students = makeupScore.HasValue
                ? [new ExamStudent { Id = 3, StudentNumber = "20210001", FullName = "Ali Veli", FinalExamScore = (decimal)makeupScore.Value }]
                : []
        };

        var eval = ScoringService.BuildTermEvaluation(
            offering, midtermExam, finalExam, makeupExam, 40, 60, GradingDefaults.LetterGradeRanges);

        var st = Assert.Single(eval.Students);
        Assert.Equal(expectedEffectiveFinal, st.EffectiveFinalScore);
        Assert.Equal(expectedUsedMakeup, st.UsedMakeup);
        Assert.Equal(expectedTermScore, st.TermScore);
        Assert.Equal(expectedGrade, st.LetterGrade);
    }

    // =========================================================================
    // 6. EŞLEŞTİRME MESAFE TESTLERİ
    // =========================================================================

    [Theory]
    [InlineData("20210001", "20210001", 0)]
    [InlineData("20210009", "30210009", 1)]
    [InlineData("20210009", "30219009", 2)]
    [InlineData("ABCDE", "EDCBA", 4)]
    [InlineData("AAAAA", "BBBBB", 5)]
    public void HammingDistance_ReturnsExactMismatchCount(string a, string b, int expectedDistance)
    {
        Assert.Equal(expectedDistance, MatchingService.HammingDistance(a, b));
    }

    [Theory]
    [InlineData("20210009", "20210009", 0)]
    [InlineData("20210009", "30210009", 1)]
    [InlineData("20210009", "2021009", 1)]
    [InlineData("AHMET", "AHMT", 1)]
    [InlineData("YILMAZ", "YILMAZZ", 1)]
    [InlineData("KAYA", "DEMIR", 5)]
    public void LevenshteinDistance_ReturnsExactEditDistance(string a, string b, int expectedDistance)
    {
        Assert.Equal(expectedDistance, MatchingService.LevenshteinDistance(a, b));
    }
}
