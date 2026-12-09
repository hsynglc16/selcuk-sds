global using MatchType = SelcukSDS.Api.Domain.MatchType;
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

public class ExamScoringAndMatchingTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly FileParsingService _fileParser = new();
    private readonly MatchingService _matchingService;
    private readonly ScoringService _scoringService;

    public ExamScoringAndMatchingTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-exam-tests-{Guid.NewGuid()}")
            .Options;
        _db = new AppDbContext(options);
        _matchingService = new MatchingService(_db, NullLogger<MatchingService>.Instance);
        _scoringService = new ScoringService(_db, _fileParser, NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void ParseOpticalFile_SupportsWindows1254TurkishEncoding_AndUsesConfiguredIndices()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var win1254 = Encoding.GetEncoding(1254);

        // 1-9 (9): "202100001"
        // 10 (1): "V"
        // 11-40 (30): "ÇAĞRI ŞİMŞEK" (30 karakter)
        // 41 (1): "A"
        // 42+: "ABCDE"
        string name30 = "ÇAĞRI ŞİMŞEK".PadRight(30, ' ');
        string rawLine = $"202100001V{name30}AABCDE";
        byte[] bytes = win1254.GetBytes(rawLine + "\r\n");

        using var ms = new MemoryStream(bytes);
        var parsed = _fileParser.ParseOpticalFile(ms, new OpticalFormSetting());

        var item = Assert.Single(parsed);
        Assert.Equal("202100001", item.ParsedStudentNumber);
        Assert.Equal("V", item.ParsedExamType);
        Assert.Equal("ÇAĞRI ŞİMŞEK", item.ParsedName);
        Assert.Equal("A", item.BookletType);
        Assert.Equal("ABCDE", item.RawAnswers);
    }

    [Fact]
    public async Task FullFiveStepWizard_FuzzyMatching_Scoring_Analysis_AndExcelExport_WorksEndToEnd()
    {
        var hasher = new BCryptPasswordHasher(workFactor: 4);
        await DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var course = await _db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var offering = await _db.CourseOfferings.SingleAsync(o => o.CourseId == course.Id);

        var exam = new Exam
        {
            OfferingId = offering.Id,
            ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.MultipleChoice,
            MaxScore = 100m,
            QuestionCount = 5,
            BookletCount = 1,
            DistributePointsDynamically = true,
            AllowMultipleCorrectOptions = true,
            CurrentStep = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();

        // ADIM 1: Sınıf listesi (.xlsx) ve Optik dosya (.txt) oluştur ve yükle
        using var classListStream = CreateClassListWorkbook(
        [
            ("202100001", "Ahmet Yılmaz"),
            ("202100009", "Çağrı Şimşek"),     // Optikte 302100009 (1 hane farklı -> Fuzzy)
            ("202100015", "Zeynep Öztürk"),    // Optikte numara yanlış ama isim aynı -> Fuzzy
            ("202100099", "Elif Demir")        // Optikte tamamen farklı -> Manual eşleştirilecek
        ]);

        var opticalLines = new[]
        {
            BuildOpticalLine("202100001", "V", "AHMET YILMAZ", "A", "ABCDE"), // 5/5 doğru -> 100
            BuildOpticalLine("302100009", "V", "CAGRI SIMSEK", "A", "ABCXX"), // 3/5 doğru -> 60 (Fuzzy No<=1)
            BuildOpticalLine("000000000", "V", "ZEYNEP ÖZTÜRK", "A", "AACDE"), // 2. soru C de kabul (A,C) -> 4/5 doğru -> 80 (Fuzzy İsim)
            BuildOpticalLine("999999999", "V", "BILINMEYEN OGR", "A", "AXXXX") // 1/5 doğru -> 20 (Unmatched -> Manual)
        };
        using var opticalStream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n", opticalLines)));

        var uploadResult = await _scoringService.UploadFilesAsync(exam.Id, classListStream, opticalStream);
        Assert.True(uploadResult.IsSuccess);
        Assert.Equal(4, uploadResult.Value!.ImportedStudentCount);
        Assert.Equal(4, uploadResult.Value.ImportedOpticalCount);

        // ADIM 2: Cevap anahtarı (5 soru -> dinamik 20'şer puan; 2. soru "A,C" çoklu doğru şık)
        var previewResult = await _scoringService.GetOpticalPreviewAsync(exam.Id);
        Assert.True(previewResult.IsSuccess);
        Assert.Equal(4, previewResult.Value!.Count);

        var keyResult = await _scoringService.SaveAnswerKeyAsync(exam.Id, new SaveAnswerKeyRequest
        {
            MaxScore = 100m,
            QuestionCount = 5,
            BookletCount = 1,
            DistributePointsDynamically = true,
            AllowMultipleCorrectOptions = true,
            Booklets =
            [
                new BookletAnswerKeyInput
                {
                    BookletType = "A",
                    Questions =
                    [
                        new ExamQuestionInput { QuestionNumber = 1, CorrectOptions = "A" },
                        new ExamQuestionInput { QuestionNumber = 2, CorrectOptions = "B,A" }, // A ve B doğru
                        new ExamQuestionInput { QuestionNumber = 3, CorrectOptions = "C" },
                        new ExamQuestionInput { QuestionNumber = 4, CorrectOptions = "D" },
                        new ExamQuestionInput { QuestionNumber = 5, CorrectOptions = "E" }
                    ]
                }
            ]
        });
        Assert.True(keyResult.IsSuccess);
        Assert.All(keyResult.Value!.Questions, q => Assert.Equal(20m, q.PointValue));

        // ADIM 3: Eşleştirme kontrolü (1 Exact, 2 Fuzzy, 1 Unmatched)
        var matchSummary = await _matchingService.RunAutomaticMatchAsync(exam.Id);
        Assert.True(matchSummary.IsSuccess);
        Assert.Equal(1, matchSummary.Value!.ExactMatchCount);
        Assert.Equal(0, matchSummary.Value.FuzzyMatchCount);
        Assert.Equal(2, matchSummary.Value.PendingMatchCount); // suspicious matches await approval
        Assert.Equal(1, matchSummary.Value.UnmatchedOpticalCount);

        var confirm = await _matchingService.ConfirmMatchesAsync(exam.Id, new ConfirmMatchesRequest { ApproveAll = true });
        Assert.True(confirm.IsSuccess);
        Assert.Equal(2, confirm.Value!.FuzzyMatchCount);
        Assert.Equal(0, confirm.Value.PendingMatchCount);
        matchSummary = confirm;

        // Manuel eşleştirme: 4. optik kaydı Elif Demir ile eşleştir
        var unmatchedOptical = matchSummary.Value.OpticalRecords.Single(r => r.MatchType == MatchType.Unmatched);
        var elifStudent = matchSummary.Value.Students.Single(s => s.StudentNumber == "202100099");

        var manualResult = await _matchingService.ApplyManualMatchAsync(exam.Id, new ManualMatchRequest
        {
            OpticalRecordId = unmatchedOptical.Id,
            ExamStudentId = elifStudent.Id
        });
        Assert.True(manualResult.IsSuccess);
        Assert.Equal(1, manualResult.Value!.ManualMatchCount);
        Assert.Equal(0, manualResult.Value.UnmatchedOpticalCount);

        // ADIM 4: Ham puan hesaplama, proje notu, bonus ve bireysel düzeltme
        var calcResult = await _scoringService.CalculateScoresAsync(exam.Id);
        Assert.True(calcResult.IsSuccess);

        var scoresByNo = calcResult.Value!.Students.ToDictionary(s => s.StudentNumber);
        Assert.Equal(100m, scoresByNo["202100001"].RawScore); // ABCDE -> 5/5
        Assert.Equal(60m, scoresByNo["202100009"].RawScore);  // ABCXX -> 3/5
        Assert.Equal(100m, scoresByNo["202100015"].RawScore); // AACDE -> 2. soru B,A olduğu için 5/5 -> 100
        Assert.Equal(20m, scoresByNo["202100099"].RawScore);  // AXXXX -> 1/5 -> 20

        // Proje notu yükle (202100009'a +10 proje puanı -> 70)
        using var projectStream = CreateProjectScoresWorkbook([("202100009", 10m)]);
        var projectResult = await _scoringService.UploadProjectScoresAsync(exam.Id, projectStream);
        Assert.True(projectResult.IsSuccess);
        Assert.Equal(70m, projectResult.Value!.Students.Single(s => s.StudentNumber == "202100009").FinalExamScore);

        // Bonus puanı ekle (+5 tüm sınıfa; 100 olanlar MaxScore=100'de sınırlanmalı)
        var bonusResult = await _scoringService.ApplyBonusAsync(exam.Id, new BonusScoreRequest { BonusScore = 5m, Reason = "Sınıf geneli telafi" });
        Assert.True(bonusResult.IsSuccess);
        scoresByNo = bonusResult.Value!.Students.ToDictionary(s => s.StudentNumber);
        Assert.Equal(100m, scoresByNo["202100001"].FinalExamScore); // 100 + 5 -> 100 (clamped)
        Assert.Equal(75m, scoresByNo["202100009"].FinalExamScore);  // 60 + 10 + 5 = 75
        Assert.Equal(100m, scoresByNo["202100015"].FinalExamScore); // 100 + 5 -> 100 (clamped)
        Assert.Equal(25m, scoresByNo["202100099"].FinalExamScore);  // 20 + 5 = 25

        // Bireysel FinalExamScore güncelleme (Elif Demir -> 45)
        var updateSingle = await _scoringService.UpdateStudentScoreAsync(exam.Id, elifStudent.Id, new UpdateStudentScoreRequest
        {
            FinalExamScore = 45m,
            Reason = "Kâğıt itirazı sonrası düzeltme"
        });
        Assert.True(updateSingle.IsSuccess);
        Assert.Equal(45m, updateSingle.Value!.FinalExamScore);

        // ADIM 5: Öğrenme çıktıları kaydet ve sınavı tamamla
        var outcomeSet = new LearningOutcomeSet
        {
            CourseId = course.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes =
            [
                new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Temel veri yapılarını ve karmaşıklık analizini kavrar." },
                new LearningOutcome { OrderNo = 2, Code = "DÖÇ2", Description = "Ağaç ve graf algoritmalarını uygular." }
            ]
        };
        _db.LearningOutcomeSets.Add(outcomeSet);
        await _db.SaveChangesAsync();
        offering.LearningOutcomeSetId = outcomeSet.Id;
        await _db.SaveChangesAsync();
        var ordered = outcomeSet.Outcomes.OrderBy(o => o.OrderNo).ToList();

        var completeResult = await _scoringService.CompleteExamAsync(exam.Id, new CompleteExamRequest
        {
            OutcomeMappings =
            [
                new OutcomeMappingInput { LearningOutcomeId = ordered[0].Id, MappedQuestionNumbers = [1, 2, 3] },
                new OutcomeMappingInput { LearningOutcomeId = ordered[1].Id, MappedQuestionNumbers = [4, 5] }
            ]
        });
        Assert.True(completeResult.IsSuccess);
        Assert.True(completeResult.Value!.IsCompleted);
        Assert.Equal(5, completeResult.Value.CurrentStep);

        // SINAV ANALİZ RAPORU: Puanlar [100, 100, 75, 45] -> Ortalama = 80, Medyan = 87.5, Min = 45, Max = 100
        var analysisResult = await _scoringService.GetExamAnalysisAsync(exam.Id, studentNumber: "202100009");
        Assert.True(analysisResult.IsSuccess);
        var analysis = analysisResult.Value!;
        Assert.Equal(4, analysis.TotalStudents);
        Assert.Equal(80m, analysis.AverageScore);
        Assert.Equal(87.5m, analysis.MedianScore);
        Assert.Equal(75m, analysis.SuccessRate); // 4 öğrenciden 3'ü >= 50
        Assert.Equal(45m, analysis.MinScore);
        Assert.Equal(100m, analysis.MaxScoreAchieved);
        Assert.Equal(26.14m, analysis.StandardDeviation); // sqrt(((20^2)+(20^2)+(-5^2)+(-35^2))/3) = sqrt(2050/3) = 26.14
        Assert.Equal(10, analysis.Histogram.Count);
        Assert.Equal(5, analysis.Questions.Count);
        Assert.Equal(2, analysis.LearningOutcomes.Count);
        Assert.NotNull(analysis.SelectedStudent);
        Assert.Equal("202100009", analysis.SelectedStudent!.StudentNumber);
        Assert.Equal(5, analysis.SelectedStudent.Answers.Count);

        // EXCEL RAPOR İNDİRME
        var excelResult = await _scoringService.ExportExamAnalysisExcelAsync(exam.Id);
        Assert.True(excelResult.IsSuccess);
        Assert.True(excelResult.Value.Content.Length > 0);
        using var exportedWb = new XLWorkbook(new MemoryStream(excelResult.Value.Content));
        Assert.Equal(3, exportedWb.Worksheets.Count);
    }

    [Fact]
    public async Task TermEvaluation_EnforcesMinimumTwoExams_AndAppliesMakeupMaxRule()
    {
        var hasher = new BCryptPasswordHasher(workFactor: 4);
        await DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var course = await _db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var offering = await _db.CourseOfferings.SingleAsync(o => o.CourseId == course.Id);

        // Tek sınav (sadece Vize) varken Dönem Değerlendirme açılmaz
        var midterm = new Exam
        {
            OfferingId = offering.Id,
            ExamType = ExamType.Midterm,
            EvaluationType = EvaluationType.OpenEnded,
            MaxScore = 100m,
            QuestionCount = 5,
            CurrentStep = 5,
            IsCompleted = true,
            Students =
            [
                new ExamStudent { StudentNumber = "202100001", FullName = "Ahmet Yılmaz", RawScore = 80m, FinalExamScore = 80m },
                new ExamStudent { StudentNumber = "202100002", FullName = "Ayşe Kaya", RawScore = 70m, FinalExamScore = 70m },
                new ExamStudent { StudentNumber = "202100003", FullName = "Mehmet Demir", RawScore = 40m, FinalExamScore = 40m }
            ]
        };
        _db.Exams.Add(midterm);
        await _db.SaveChangesAsync();

        var prematureEval = await _scoringService.GetTermEvaluationAsync(offering.Id);
        Assert.False(prematureEval.IsSuccess);

        // Final ve Bütünleme ekle
        var finalExam = new Exam
        {
            OfferingId = offering.Id,
            ExamType = ExamType.Final,
            EvaluationType = EvaluationType.OpenEnded,
            MaxScore = 100m,
            QuestionCount = 5,
            CurrentStep = 5,
            IsCompleted = true,
            Students =
            [
                new ExamStudent { StudentNumber = "202100001", FullName = "Ahmet Yılmaz", RawScore = 95m, FinalExamScore = 95m },
                new ExamStudent { StudentNumber = "202100002", FullName = "Ayşe Kaya", RawScore = 50m, FinalExamScore = 50m },
                new ExamStudent { StudentNumber = "202100003", FullName = "Mehmet Demir", RawScore = 60m, FinalExamScore = 60m }
            ]
        };

        var makeupExam = new Exam
        {
            OfferingId = offering.Id,
            ExamType = ExamType.Makeup,
            EvaluationType = EvaluationType.OpenEnded,
            MaxScore = 100m,
            QuestionCount = 5,
            CurrentStep = 5,
            IsCompleted = true,
            Students =
            [
                // Ayşe Bütünlemede 85 aldı -> Max(50, 85) = 85 (lehine)
                new ExamStudent { StudentNumber = "202100002", FullName = "Ayşe Kaya", RawScore = 85m, FinalExamScore = 85m },
                // Mehmet Bütünlemede 30 aldı -> Max(60, 30) = 60 (öğrenci lehine Final korunur!)
                new ExamStudent { StudentNumber = "202100003", FullName = "Mehmet Demir", RawScore = 30m, FinalExamScore = 30m }
            ]
        };

        _db.Exams.AddRange(finalExam, makeupExam);
        await _db.SaveChangesAsync();

        var termResult = await _scoringService.GetTermEvaluationAsync(offering.Id);
        Assert.True(termResult.IsSuccess);
        var eval = termResult.Value!;

        var byNo = eval.Students.ToDictionary(s => s.StudentNumber);

        // Ahmet: 80*0.4 + 95*0.6 = 32 + 57 = 89 -> BA
        Assert.Equal(95m, byNo["202100001"].EffectiveFinalScore);
        Assert.False(byNo["202100001"].UsedMakeup);
        Assert.Equal(89m, byNo["202100001"].TermScore);
        Assert.Equal("BA", byNo["202100001"].LetterGrade);

        // Ayşe: 70*0.4 + Max(50,85)*0.6 = 28 + 51 = 79 -> BB
        Assert.Equal(85m, byNo["202100002"].EffectiveFinalScore);
        Assert.True(byNo["202100002"].UsedMakeup);
        Assert.Equal(79m, byNo["202100002"].TermScore);
        Assert.Equal("BB", byNo["202100002"].LetterGrade);

        // Mehmet: 40*0.4 + Max(60,30)*0.6 = 16 + 36 = 52 -> DC
        Assert.Equal(60m, byNo["202100003"].EffectiveFinalScore);
        Assert.False(byNo["202100003"].UsedMakeup);
        Assert.Equal(52m, byNo["202100003"].TermScore);
        Assert.Equal("DC", byNo["202100003"].LetterGrade);
    }

    private static string BuildOpticalLine(string studentNo, string examType, string name, string booklet, string answers) =>
        $"{studentNo.PadRight(9)[..9]}{examType.PadRight(1)[..1]}{name.PadRight(30)[..30]}{booklet.PadRight(1)[..1]}{answers}";

    private static MemoryStream CreateClassListWorkbook(IReadOnlyList<(string No, string Name)> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("SinifListesi");
        ws.Cell(1, 1).Value = "Öğrenci No";
        ws.Cell(1, 2).Value = "Ad Soyad";

        for (int i = 0; i < rows.Count; i++)
        {
            ws.Cell(i + 2, 1).Value = rows[i].No;
            ws.Cell(i + 2, 2).Value = rows[i].Name;
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private static MemoryStream CreateProjectScoresWorkbook(IReadOnlyList<(string No, decimal Score)> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("ProjeNotlari");
        ws.Cell(1, 1).Value = "Öğrenci No";
        ws.Cell(1, 2).Value = "Proje Notu";

        for (int i = 0; i < rows.Count; i++)
        {
            ws.Cell(i + 2, 1).Value = rows[i].No;
            ws.Cell(i + 2, 2).Value = rows[i].Score;
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Outcome_mappings_are_per_exam_and_texts_cannot_be_sent()
    {
        var hasher = new BCryptPasswordHasher(workFactor: 4);
        await DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var course = await _db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var offering = await _db.CourseOfferings.SingleAsync(o => o.CourseId == course.Id);
        var set = new LearningOutcomeSet
        {
            CourseId = course.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes = [new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Çıktı" }]
        };
        _db.LearningOutcomeSets.Add(set);
        await _db.SaveChangesAsync();
        offering.LearningOutcomeSetId = set.Id;
        var examA = new Exam { OfferingId = offering.Id, ExamType = ExamType.Midterm, QuestionCount = 5 };
        var examB = new Exam { OfferingId = offering.Id, ExamType = ExamType.Final, QuestionCount = 5 };
        _db.Exams.AddRange(examA, examB);
        await _db.SaveChangesAsync();
        var outcomeId = set.Outcomes.Single().Id;

        Assert.True((await _scoringService.CompleteExamAsync(examA.Id, new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [1, 2] }] })).IsSuccess);
        Assert.True((await _scoringService.CompleteExamAsync(examB.Id, new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [5] }] })).IsSuccess);

        Assert.Equal([1, 2], (await _scoringService.GetLearningOutcomesAsync(examA.Id)).Value!.Single().MappedQuestionNumbers);
        Assert.Equal([5], (await _scoringService.GetLearningOutcomesAsync(examB.Id)).Value!.Single().MappedQuestionNumbers);

        var legacy = await _scoringService.CompleteExamAsync(examA.Id, new CompleteExamRequest
            { LearningOutcomes = System.Text.Json.JsonDocument.Parse("[{\"description\":\"x\"}]").RootElement });
        Assert.False(legacy.IsSuccess);
        Assert.Equal(ServiceErrorType.Validation, legacy.ErrorType);

        async Task AssertRejectedAsync(CompleteExamRequest req)
        {
            var r = await _scoringService.CompleteExamAsync(examA.Id, req);
            Assert.False(r.IsSuccess);
            Assert.Equal(ServiceErrorType.Validation, r.ErrorType);
        }

        await AssertRejectedAsync(new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = 999999, MappedQuestionNumbers = [1] }] });
        await AssertRejectedAsync(new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [6] }] });
        await AssertRejectedAsync(new CompleteExamRequest
        {
            OutcomeMappings =
            [
                new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [1] },
                new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [2] }
            ]
        });
        await AssertRejectedAsync(new CompleteExamRequest { OutcomeMappings = [null!] });
        await AssertRejectedAsync(new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = null! }] });

        Assert.Equal([1, 2], (await _scoringService.GetLearningOutcomesAsync(examA.Id)).Value!.Single().MappedQuestionNumbers);
    }
}
