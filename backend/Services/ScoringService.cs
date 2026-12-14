using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Booklets;

namespace SelcukSDS.Api.Services;

public interface IScoringService
{
    Task<ServiceResult<UploadFilesResponse>> UploadFilesAsync(
        int examId, Stream? classListStream, Stream? opticalStream, CancellationToken ct = default);

    Task<ServiceResult<IReadOnlyList<OpticalPreviewItemDto>>> GetOpticalPreviewAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<AnswerKeyResponse>> GetAnswerKeyAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<AnswerKeyResponse>> SaveAnswerKeyAsync(
        int examId, SaveAnswerKeyRequest request, CancellationToken ct = default);

    Task<ServiceResult<ScoresOverviewResponse>> GetScoresAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<ScoresOverviewResponse>> CalculateScoresAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<ScoresOverviewResponse>> UploadProjectScoresAsync(
        int examId, Stream excelStream, CancellationToken ct = default, string? reason = null);

    Task<ServiceResult<IReadOnlyList<ScoreChangeDto>>> GetScoreChangesAsync(
        int examId, int? studentId = null, CancellationToken ct = default);

    Task<ServiceResult<ExamStudentDto>> RevertLastScoreChangeAsync(
        int examId, int studentId, string? reason, CancellationToken ct = default);

    Task<ServiceResult<ScoresOverviewResponse>> ApplyBonusAsync(
        int examId, BonusScoreRequest request, CancellationToken ct = default);

    Task<ServiceResult<ExamStudentDto>> UpdateStudentScoreAsync(
        int examId, int studentId, UpdateStudentScoreRequest request, CancellationToken ct = default);

    Task<ServiceResult<ScoresOverviewResponse>> BatchUpdateStudentScoresAsync(
        int examId, BatchUpdateStudentScoresRequest request, CancellationToken ct = default);

    Task<ServiceResult<IReadOnlyList<LearningOutcomeDto>>> GetLearningOutcomesAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<ExamSummaryDto>> CompleteExamAsync(
        int examId, CompleteExamRequest request, CancellationToken ct = default);

    Task<ServiceResult<ExamAnalysisResponse>> GetExamAnalysisAsync(
        int examId, int? studentId = null, string? studentNumber = null, CancellationToken ct = default);

    Task<ServiceResult<(byte[] Content, string FileName)>> ExportExamAnalysisExcelAsync(
        int examId, CancellationToken ct = default);

    Task<ServiceResult<TermEvaluationResponse>> GetTermEvaluationAsync(
        int offeringId, CancellationToken ct = default);

    Task<ServiceResult<(byte[] Content, string FileName)>> ExportTermEvaluationExcelAsync(
        int offeringId, CancellationToken ct = default);
}

public sealed class ScoringService(
    AppDbContext db,
    IFileParsingService fileParser,
    ILogger<ScoringService> logger,
    ICurrentUser? currentUser = null,
    IAuditLogger? audit = null) : IScoringService
{
    public const string ReasonRequiredMessage = "Not değişikliği için gerekçe zorunludur.";

    private static readonly string[] StandardOptions = ["A", "B", "C", "D", "E"];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public const string PendingMatchesMessage =
        "Onay bekleyen şüpheli (esnek) eşleşmeler var. Veri Eşleştirme adımında her birini onaylayın veya reddedin; onaylanmadan puanlama ve tamamlama yapılamaz.";

    // ==================== ADIM 1: DOSYA YÜKLEME ====================

    public async Task<ServiceResult<UploadFilesResponse>> UploadFilesAsync(
        int examId, Stream? classListStream, Stream? opticalStream, CancellationToken ct = default)
    {
        if (classListStream is null && opticalStream is null)
        {
            return ServiceResult<UploadFilesResponse>.Fail(
                ServiceErrorType.Validation,
                "En az bir dosya (Sınıf Listesi .xlsx veya Optik Dosya .txt) yüklenmelidir.");
        }

        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<UploadFilesResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        int? detectedQuestionCount = null;
        var warnings = new List<string>();

        if (classListStream is not null)
        {
            IReadOnlyList<ParsedClassStudent> parsedStudents;
            try
            {
                parsedStudents = fileParser.ParseClassListExcel(classListStream);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Sınıf listesi Excel dosyası okunamadı (ExamId: {ExamId}).", examId);
                return ServiceResult<UploadFilesResponse>.Fail(
                    ServiceErrorType.Validation,
                    "Sınıf listesi okunamadı: dosya geçerli bir Excel (.xlsx) dosyası değil. Sınıf listesi kutusuna .xlsx, optik dosya kutusuna optik okuyucunun .txt çıktısını seçtiğinizden emin olun.");
            }

            if (parsedStudents.Count == 0)
            {
                return ServiceResult<UploadFilesResponse>.Fail(
                    ServiceErrorType.Validation,
                    "Excel dosyasında geçerli 'Öğrenci No' ve 'Ad Soyad' satırı bulunamadı.");
            }

            // Mevcut optik kayıtların eşleşmelerini temizle ve sınıf listesini yenile
            var existingOpticals = await db.OpticalRecords.Where(r => r.ExamId == examId).ToListAsync(ct);
            foreach (var rec in existingOpticals)
            {
                rec.MatchedExamStudentId = null;
                rec.MatchType = MatchType.Unmatched;
            }

            var existingStudents = await db.ExamStudents.Where(s => s.ExamId == examId).ToListAsync(ct);
            db.ExamStudents.RemoveRange(existingStudents);
            await db.SaveChangesAsync(ct);

            // Classic exam lists may carry "Soru 1".."Soru N" columns: the question count comes from the list.
            var keepsQuestionScores = exam.EvaluationType is EvaluationType.OpenEnded or EvaluationType.Mixed;
            var questionNumbers = exam.EvaluationType == EvaluationType.OpenEnded
                ? parsedStudents.Where(p => p.QuestionScores is not null).SelectMany(p => p.QuestionScores!.Keys).ToHashSet()
                : [];
            if (questionNumbers.Count > 0)
            {
                detectedQuestionCount = questionNumbers.Max();
                exam.QuestionCount = detectedQuestionCount.Value;
                var perQuestionMax = Math.Round(exam.MaxScore / detectedQuestionCount.Value, 2, MidpointRounding.AwayFromZero);
                if (parsedStudents.Any(p => p.QuestionScores?.Values.Any(v => v > perQuestionMax) == true))
                {
                    warnings.Add($"Bazı soru puanları soru başına {perQuestionMax:0.##} puanı aşıyor; analizde sorular eşit ağırlıklı ({exam.MaxScore:0.##} / {detectedQuestionCount}) kabul edilir.");
                }
            }

            var totalMismatches = 0;
            var newStudents = parsedStudents.Select(p =>
            {
                var questionScores = keepsQuestionScores ? p.QuestionScores : null;
                decimal? initial = exam.EvaluationType == EvaluationType.Mixed ? (p.InitialScore is < 0m ? -1m : null) : p.InitialScore;
                if (exam.EvaluationType == EvaluationType.OpenEnded && questionScores is not null && initial is >= 0m)
                {
                    // The per-question points are the source of truth; a differing total column is reported.
                    var sum = questionScores.Values.Sum();
                    if (Math.Abs(sum - initial.Value) > 0.01m) totalMismatches++;
                    initial = sum;
                }

                decimal? raw = null;
                if (initial.HasValue)
                {
                    raw = initial.Value < 0m
                        ? -1m
                        : ClampScore(initial.Value, exam.MaxScore);
                }
                else if (exam.EvaluationType == EvaluationType.OpenEnded)
                {
                    raw = 0m;
                }

                return new ExamStudent
                {
                    ExamId = examId,
                    StudentNumber = p.StudentNumber.Trim(),
                    FullName = p.FullName.Trim(),
                    RawScore = raw,
                    ProjectScore = 0m,
                    BonusScore = 0m,
                    ManualAdjustment = 0m,
                    FinalExamScore = raw,
                    QuestionScoresJson = questionScores is null || raw is < 0m || p.InitialScore is < 0m ? null : QuestionScoreMath.Serialize(questionScores)
                };
            }).ToList();

            if (totalMismatches > 0)
            {
                warnings.Add($"{totalMismatches} öğrencide Toplam sütunu soru puanlarının toplamıyla uyuşmuyor; soru puanlarının toplamı kullanıldı.");
            }

            db.ExamStudents.AddRange(newStudents);
            await db.SaveChangesAsync(ct);
        }

        if (opticalStream is not null)
        {
            var opticalSettings = await db.OpticalFormSettings
                .AsNoTracking()
                .OrderByDescending(s => s.IsActive)
                .ThenBy(s => s.Id)
                .FirstOrDefaultAsync(ct)
                ?? new OpticalFormSetting();

            IReadOnlyList<ParsedOpticalLine> parsedLines;
            try
            {
                parsedLines = fileParser.ParseOpticalFile(opticalStream, opticalSettings);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Optik dosya okunamadı (ExamId: {ExamId}).", examId);
                return ServiceResult<UploadFilesResponse>.Fail(
                    ServiceErrorType.Validation,
                    "Optik dosya okunamadı: optik okuyucunun .txt çıktısını seçtiğinizden emin olun (sınıf listesi .xlsx dosyası optik kutusuna yüklenmemeli).");
            }

            if (parsedLines.Count == 0)
            {
                return ServiceResult<UploadFilesResponse>.Fail(
                    ServiceErrorType.Validation,
                    "Optik dosyada okunabilir satır bulunamadı.");
            }

            var existingOpticals = await db.OpticalRecords.Where(r => r.ExamId == examId).ToListAsync(ct);
            db.OpticalRecords.RemoveRange(existingOpticals);
            await db.SaveChangesAsync(ct);

            var newOpticals = parsedLines.Select(line => new OpticalRecord
            {
                ExamId = examId,
                RawLine = line.RawLine,
                ParsedStudentNumber = line.ParsedStudentNumber,
                ParsedExamType = line.ParsedExamType,
                ParsedName = line.ParsedName,
                BookletType = line.BookletType,
                RawAnswers = line.RawAnswers,
                MatchedExamStudentId = null,
                MatchType = MatchType.Unmatched
            }).ToList();

            db.OpticalRecords.AddRange(newOpticals);

            // Soru sayısı optikten: cevap anahtarı satırının (yoksa en uzun cevap dizisinin) uzunluğu.
            // Kaydedilmiş bir cevap anahtarı varsa ona dokunulmaz; yalnızca uyarı verilir.
            var keyRow = newOpticals.FirstOrDefault(OpticalMarks.IsAnswerKeyRow);
            var opticalQuestionCount = keyRow is not null
                ? (keyRow.RawAnswers ?? string.Empty).TrimEnd().Length
                : newOpticals.Select(r => (r.RawAnswers ?? string.Empty).TrimEnd().Length).DefaultIfEmpty(0).Max();
            // Karma sınavda klasik sorular optikte yer almaz; soru sayısı cevap anahtarında girilir.
            if (exam.EvaluationType == EvaluationType.MultipleChoice && opticalQuestionCount is >= 1 and <= 200)
            {
                var hasKey = await db.ExamQuestions.AnyAsync(q => q.ExamId == examId, ct);
                if (!hasKey)
                {
                    exam.QuestionCount = opticalQuestionCount;
                    detectedQuestionCount ??= opticalQuestionCount;
                }
                else if (opticalQuestionCount != exam.QuestionCount)
                {
                    warnings.Add($"Optik dosyada {opticalQuestionCount} soru var, kayıtlı cevap anahtarı {exam.QuestionCount} soru. Cevap Anahtarı adımında soru sayısını kontrol edin.");
                }
            }

            await db.SaveChangesAsync(ct);
        }

        // Hem öğrenci listesi hem optik kayıtlar mevcutsa otomatik eşleştirmeyi çalıştır
        var allStudents = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var allOpticals = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        if (allStudents.Count > 0 && allOpticals.Count > 0)
        {
            MatchingService.MatchRecordsInMemory(allStudents, allOpticals, preserveManualMatches: false);
            if (exam.CurrentStep < 2)
            {
                exam.CurrentStep = 2;
            }
        }
        else if (exam.EvaluationType == EvaluationType.OpenEnded && allStudents.Count > 0)
        {
            if (exam.CurrentStep < 4)
            {
                exam.CurrentStep = 4;
            }
        }

        var questions = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).ToListAsync(ct);
        if (questions.Count > 0 && allStudents.Count > 0)
        {
            RecalculateScoresInMemory(exam, allStudents, allOpticals, questions);
        }

        await db.SaveChangesAsync(ct);

        var studentById = allStudents.ToDictionary(s => s.Id);
        var opticalByStudentId = allOpticals
            .Where(r => r.MatchedExamStudentId.HasValue)
            .GroupBy(r => r.MatchedExamStudentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var studentDtos = allStudents.Select(s =>
        {
            opticalByStudentId.TryGetValue(s.Id, out var rec);
            return ToStudentDto(s, rec);
        }).ToList();

        var previewDtos = allOpticals.Select((r, idx) =>
        {
            ExamStudent? matched = r.MatchedExamStudentId.HasValue && studentById.TryGetValue(r.MatchedExamStudentId.Value, out var s)
                ? s
                : null;
            return ToOpticalPreviewDto(r, idx + 1, matched);
        }).ToList();

        return ServiceResult<UploadFilesResponse>.Ok(new UploadFilesResponse(
            exam.Id,
            exam.CurrentStep,
            allStudents.Count,
            allOpticals.Count,
            studentDtos,
            previewDtos,
            detectedQuestionCount,
            warnings.Count > 0 ? warnings : null));
    }

    public async Task<ServiceResult<IReadOnlyList<OpticalPreviewItemDto>>> GetOpticalPreviewAsync(
        int examId, CancellationToken ct = default)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return ServiceResult<IReadOnlyList<OpticalPreviewItemDto>>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .AsNoTracking()
            .Where(s => s.ExamId == examId)
            .ToDictionaryAsync(s => s.Id, ct);

        var records = await db.OpticalRecords
            .AsNoTracking()
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var dtos = records.Select((r, idx) =>
        {
            ExamStudent? matched = r.MatchedExamStudentId.HasValue && students.TryGetValue(r.MatchedExamStudentId.Value, out var s)
                ? s
                : null;
            return ToOpticalPreviewDto(r, idx + 1, matched);
        }).ToList();

        return ServiceResult<IReadOnlyList<OpticalPreviewItemDto>>.Ok(dtos);
    }

    // ==================== ADIM 2: CEVAP ANAHTARI ====================

    public async Task<ServiceResult<AnswerKeyResponse>> GetAnswerKeyAsync(
        int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var questions = await db.ExamQuestions
            .AsNoTracking()
            .Where(q => q.ExamId == examId)
            .OrderBy(q => q.BookletType)
            .ThenBy(q => q.QuestionNumber)
            .Select(q => new ExamQuestionDto(q.Id, q.BookletType, q.QuestionNumber, q.PointValue, q.CorrectOptions, q.IsCancelled,
                q.CanonicalQuestionNumber, q.OptionMap, q.IsOpenEnded))
            .ToListAsync(ct);

        return ServiceResult<AnswerKeyResponse>.Ok(new AnswerKeyResponse(
            exam.Id,
            exam.MaxScore,
            exam.QuestionCount,
            exam.BookletCount,
            exam.DistributePointsDynamically,
            exam.AllowMultipleCorrectOptions,
            exam.CurrentStep,
            questions,
            exam.AnswerKeyApprovedAt != null,
            exam.AnswerKeyApprovedAt,
            exam.BookletCount <= 1 || exam.BookletMappingConfirmedAt != null));
    }

    public async Task<ServiceResult<AnswerKeyResponse>> SaveAnswerKeyAsync(
        int examId, SaveAnswerKeyRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        if (request.MaxScore <= 0)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.Validation, "Maksimum puan 0'dan büyük olmalıdır.");
        }

        if (request.QuestionCount <= 0)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.Validation, "Soru sayısı 0'dan büyük olmalıdır.");
        }

        if (request.BookletCount is < 1 or > 26)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.Validation, "Kitapçık sayısı 1 ile 26 arasında olmalıdır.");
        }

        var dynamicPoint = Math.Round(request.MaxScore / request.QuestionCount, 3, MidpointRounding.AwayFromZero);
        var expectedBooklets = Enumerable.Range(0, request.BookletCount)
            .Select(i => ((char)('A' + i)).ToString())
            .ToList();

        var bookletInputs = (request.Booklets ?? [])
            .GroupBy(b => (b.BookletType ?? "A").Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var newQuestions = new List<ExamQuestion>();
        // Karma sınavda klasik sorular kitapçıklar arasında aynı numarada kabul edilir (A kitapçığındaki işaret esas alınır).
        var openEndedNumbers = exam.EvaluationType == EvaluationType.Mixed && bookletInputs.TryGetValue("A", out var bookletA)
            ? (bookletA.Questions ?? []).Where(q => q.IsOpenEnded).Select(q => q.QuestionNumber).ToHashSet()
            : [];
        if (exam.EvaluationType == EvaluationType.Mixed && openEndedNumbers.Count == request.QuestionCount)
        {
            return ServiceResult<AnswerKeyResponse>.Fail(ServiceErrorType.Validation,
                "Karma sınavda en az bir çoktan seçmeli soru olmalıdır; tüm sorular klasikse sınav türünü \"Açık Uçlu\" seçin.");
        }

        foreach (var booklet in expectedBooklets)
        {
            bookletInputs.TryGetValue(booklet, out var bookletInput);
            var questionInputsByNo = (bookletInput?.Questions ?? [])
                .GroupBy(q => q.QuestionNumber)
                .ToDictionary(g => g.Key, g => g.First());

            var rawAnswers = bookletInput?.RawAnswers ?? string.Empty;

            for (int qNo = 1; qNo <= request.QuestionCount; qNo++)
            {
                string rawOption;
                decimal pointValue;
                bool isCancelled = false;

                if (questionInputsByNo.TryGetValue(qNo, out var qInput))
                {
                    rawOption = qInput.CorrectOptions;
                    isCancelled = qInput.IsCancelled;
                    pointValue = request.DistributePointsDynamically
                        ? dynamicPoint
                        : (qInput.PointValue ?? dynamicPoint);
                }
                else if (qNo - 1 < rawAnswers.Length && !char.IsWhiteSpace(rawAnswers[qNo - 1]))
                {
                    rawOption = rawAnswers[qNo - 1].ToString();
                    pointValue = dynamicPoint;
                }
                else
                {
                    return ServiceResult<AnswerKeyResponse>.Fail(
                        ServiceErrorType.Validation,
                        $"{booklet} kitapçığı {qNo}. soru için doğru şık belirtilmedi.");
                }

                var isOpen = openEndedNumbers.Contains(qNo);
                var normalizedOptions = isOpen ? string.Empty : NormalizeCorrectOptions(rawOption);
                if (string.IsNullOrEmpty(normalizedOptions) && !isCancelled && !isOpen)
                {
                    return ServiceResult<AnswerKeyResponse>.Fail(
                        ServiceErrorType.Validation,
                        $"{booklet} kitapçığı {qNo}. soru için geçerli bir şık (A-E) girilmelidir.");
                }

                if (!request.AllowMultipleCorrectOptions && normalizedOptions.Contains(',', StringComparison.Ordinal))
                {
                    return ServiceResult<AnswerKeyResponse>.Fail(
                        ServiceErrorType.Validation,
                        $"Çoklu doğru şık seçeneği kapalıyken {booklet} kitapçığı {qNo}. soruya birden fazla şık ({normalizedOptions}) atanamaz.");
                }

                if (pointValue < 0)
                {
                    return ServiceResult<AnswerKeyResponse>.Fail(
                        ServiceErrorType.Validation,
                        $"{booklet} kitapçığı {qNo}. sorunun puanı negatif olamaz.");
                }

                newQuestions.Add(new ExamQuestion
                {
                    ExamId = examId,
                    BookletType = booklet,
                    QuestionNumber = qNo,
                    PointValue = pointValue,
                    CorrectOptions = normalizedOptions,
                    IsCancelled = isCancelled,
                    IsOpenEnded = isOpen
                });
            }
        }

        exam.MaxScore = request.MaxScore;
        exam.QuestionCount = request.QuestionCount;
        exam.BookletCount = request.BookletCount;
        exam.DistributePointsDynamically = request.DistributePointsDynamically;
        exam.AllowMultipleCorrectOptions = request.AllowMultipleCorrectOptions;
        if (exam.CurrentStep < 3)
        {
            exam.CurrentStep = 3;
        }

        var existingQuestions = await db.ExamQuestions.Where(q => q.ExamId == examId).ToListAsync(ct);

        // Kitapçık eşleştirmesi anahtar yeniden kaydedilince korunur (soru/kitapçık sayısı değişmediyse).
        var structureChanged = existingQuestions.Count != newQuestions.Count
                               || existingQuestions.Select(q => q.BookletType).Distinct().Count() != request.BookletCount;
        if (!structureChanged)
        {
            var previous = existingQuestions.ToDictionary(q => (q.BookletType, q.QuestionNumber));
            foreach (var q in newQuestions)
            {
                if (previous.TryGetValue((q.BookletType, q.QuestionNumber), out var old))
                {
                    q.CanonicalQuestionNumber = old.CanonicalQuestionNumber;
                    q.OptionMap = old.OptionMap;
                }
            }
        }
        else
        {
            exam.BookletMappingConfirmedAt = null;
            exam.BookletMappingConfirmedById = null;
        }

        // Anahtar her kaydedilişte yeniden onay ister; onay kutusu işaretliyse bu kayıt onaydır.
        if (request.Approve)
        {
            exam.AnswerKeyApprovedAt = DateTime.UtcNow;
            exam.AnswerKeyApprovedById = currentUser?.UserId;
        }
        else
        {
            exam.AnswerKeyApprovedAt = null;
            exam.AnswerKeyApprovedById = null;
        }

        db.ExamQuestions.RemoveRange(existingQuestions);
        db.ExamQuestions.AddRange(newQuestions);
        audit?.Record(request.Approve ? AuditActions.AnswerKeyApproved : AuditActions.AnswerKeySaved, nameof(Exam), examId,
            null, new { request.QuestionCount, request.BookletCount, request.MaxScore, approved = request.Approve },
            departmentId: await db.Exams.Where(e => e.Id == examId).Select(e => (int?)e.Offering.Course.DepartmentId).FirstOrDefaultAsync(ct));

        // Öğrenciler ve optik kayıtlar yüklüyse puanları otomatik güncelle
        var students = await db.ExamStudents.Where(s => s.ExamId == examId).ToListAsync(ct);
        var opticals = await db.OpticalRecords.Where(r => r.ExamId == examId).ToListAsync(ct);
        if (students.Count > 0)
        {
            RecalculateScoresInMemory(exam, students, opticals, newQuestions);
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Sınav {ExamId} cevap anahtarı kaydedildi ({BookletCount} kitapçık, {QuestionCount} soru).",
            examId, exam.BookletCount, exam.QuestionCount);

        return await GetAnswerKeyAsync(examId, ct);
    }

    // ==================== ADIM 4: PUAN HESAPLAMA, PROJE VE BONUS ====================

    public async Task<ServiceResult<ScoresOverviewResponse>> GetScoresAsync(int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .AsNoTracking()
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var opticals = await db.OpticalRecords
            .AsNoTracking()
            .Where(r => r.ExamId == examId)
            .ToListAsync(ct);

        return ServiceResult<ScoresOverviewResponse>.Ok(BuildScoresOverview(exam, students, opticals));
    }

    public async Task<ServiceResult<ScoresOverviewResponse>> CalculateScoresAsync(int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var opticals = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .ToListAsync(ct);

        var questions = await db.ExamQuestions
            .AsNoTracking()
            .Where(q => q.ExamId == examId)
            .ToListAsync(ct);

        if (exam.EvaluationType != EvaluationType.OpenEnded && questions.Count == 0)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(
                ServiceErrorType.Validation,
                "Puan hesaplaması için önce cevap anahtarı kaydedilmelidir.");
        }

        if (exam.EvaluationType == EvaluationType.Mixed)
        {
            var overLimit = FindClassicScoresOverLimit(students, questions);
            if (overLimit.Count > 0)
            {
                return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.Validation,
                    "Klasik soru puanı soru puanını aşıyor; sınıf listesini düzeltip yeniden yükleyin: " + string.Join("; ", overLimit.Take(10))
                    + (overLimit.Count > 10 ? $" (+{overLimit.Count - 10} kayıt daha)" : "") + ".");
            }
        }

        RecalculateScoresInMemory(exam, students, opticals, questions);

        if (exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<ScoresOverviewResponse>.Ok(BuildScoresOverview(exam, students, opticals));
    }

    /// <summary>Karma sınavda "Soru N" sütununa yazılıp o sorunun puan değerini aşan girişler ("öğrenci no – Soru N: girilen / en çok").</summary>
    internal static List<string> FindClassicScoresOverLimit(IEnumerable<ExamStudent> students, IEnumerable<ExamQuestion> questions)
    {
        var classic = questions.Where(q => q.IsOpenEnded && !q.IsCancelled)
            .GroupBy(q => q.QuestionNumber)
            .ToDictionary(g => g.Key, g => g.Max(q => q.PointValue));
        var result = new List<string>();
        if (classic.Count == 0) return result;
        foreach (var st in students.OrderBy(s => s.StudentNumber))
        {
            foreach (var (qNo, value) in QuestionScoreMath.Parse(st.QuestionScoresJson).OrderBy(kv => kv.Key))
            {
                if (classic.TryGetValue(qNo, out var max) && value > max)
                {
                    result.Add($"{st.StudentNumber} – Soru {qNo}: {value:0.##} / en çok {max:0.##}");
                }
            }
        }

        return result;
    }

    public async Task<ServiceResult<ScoresOverviewResponse>> UploadProjectScoresAsync(
        int examId, Stream excelStream, CancellationToken ct = default, string? reason = null)
    {
        reason = string.IsNullOrWhiteSpace(reason) ? "Proje notları Excel dosyasından yüklendi" : reason;
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        IReadOnlyList<ParsedProjectScore> parsedScores;
        try
        {
            parsedScores = fileParser.ParseProjectScoresExcel(excelStream);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Proje notları Excel dosyası okunamadı (ExamId: {ExamId}).", examId);
            return ServiceResult<ScoresOverviewResponse>.Fail(
                ServiceErrorType.Validation,
                "Proje notları okunamadı: dosya geçerli bir Excel (.xlsx) dosyası değil.");
        }

        if (parsedScores.Count == 0)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(
                ServiceErrorType.Validation,
                "Excel dosyasında geçerli öğrenci numarası ve proje puanı bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var studentByNo = students
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var tracker = NewTracker(examId, reason);
        foreach (var item in parsedScores)
        {
            if (studentByNo.TryGetValue(item.StudentNumber.Trim(), out var student))
            {
                var before = ScoreHistory.Take(student);
                student.ProjectScore = Math.Round(Math.Clamp(item.ProjectScore, 0m, exam.MaxScore), 2, MidpointRounding.AwayFromZero);
                student.FinalExamScore = ComputeFinalExamScore(student, exam.MaxScore);
                tracker.Track(student, before);
            }
        }
        tracker.Flush("ProjectUpload");

        if (exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);

        var opticals = await db.OpticalRecords.AsNoTracking().Where(r => r.ExamId == examId).ToListAsync(ct);
        return ServiceResult<ScoresOverviewResponse>.Ok(BuildScoresOverview(exam, students, opticals));
    }

    public async Task<ServiceResult<ScoresOverviewResponse>> ApplyBonusAsync(
        int examId, BonusScoreRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.Validation, ReasonRequiredMessage, ErrorCodes.ReasonRequired);
        }

        var targetIds = request.StudentIds is { Count: > 0 }
            ? request.StudentIds.ToHashSet()
            : null;
        var tracker = NewTracker(examId, request.Reason);

        foreach (var student in students)
        {
            if (targetIds is not null && !targetIds.Contains(student.Id))
            {
                continue;
            }

            if (student.RawScore == -1m || student.FinalExamScore == -1m)
            {
                continue;
            }

            var before = ScoreHistory.Take(student);
            student.BonusScore = request.Additive
                ? Math.Round(student.BonusScore + request.BonusScore, 2, MidpointRounding.AwayFromZero)
                : Math.Round(request.BonusScore, 2, MidpointRounding.AwayFromZero);

            student.FinalExamScore = ComputeFinalExamScore(student, exam.MaxScore);
            tracker.Track(student, before);
        }
        tracker.Flush("Bonus");

        if (exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);

        var opticals = await db.OpticalRecords.AsNoTracking().Where(r => r.ExamId == examId).ToListAsync(ct);
        return ServiceResult<ScoresOverviewResponse>.Ok(BuildScoresOverview(exam, students, opticals));
    }

    public async Task<ServiceResult<ExamStudentDto>> UpdateStudentScoreAsync(
        int examId, int studentId, UpdateStudentScoreRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var student = await db.ExamStudents.FirstOrDefaultAsync(s => s.Id == studentId && s.ExamId == examId, ct);
        if (student is null)
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.NotFound, "Öğrenci kaydı bulunamadı.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.Validation, ReasonRequiredMessage, ErrorCodes.ReasonRequired);
        }

        var tracker = NewTracker(examId, request.Reason);
        var before = ScoreHistory.Take(student);
        ApplyScoreMutations(student, exam.MaxScore, request.RawScore, request.ProjectScore, request.BonusScore, request.ManualAdjustment, request.FinalExamScore);
        tracker.Track(student, before);
        tracker.Flush("ManualEdit");

        if (exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);

        var matchedOptical = await db.OpticalRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ExamId == examId && r.MatchedExamStudentId == student.Id, ct);

        return ServiceResult<ExamStudentDto>.Ok(ToStudentDto(student, matchedOptical));
    }

    public async Task<ServiceResult<ScoresOverviewResponse>> BatchUpdateStudentScoresAsync(
        int examId, BatchUpdateStudentScoresRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);
        var studentById = students.ToDictionary(s => s.Id);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return ServiceResult<ScoresOverviewResponse>.Fail(ServiceErrorType.Validation, ReasonRequiredMessage, ErrorCodes.ReasonRequired);
        }

        var tracker = NewTracker(examId, request.Reason);
        foreach (var item in request.Items)
        {
            if (!studentById.TryGetValue(item.StudentId, out var student))
            {
                continue;
            }

            var before = ScoreHistory.Take(student);
            ApplyScoreMutations(student, exam.MaxScore, null, item.ProjectScore, item.BonusScore, item.ManualAdjustment, item.FinalExamScore);
            tracker.Track(student, before);
        }
        tracker.Flush("BatchEdit");

        if (exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);

        var opticals = await db.OpticalRecords.AsNoTracking().Where(r => r.ExamId == examId).ToListAsync(ct);
        return ServiceResult<ScoresOverviewResponse>.Ok(BuildScoresOverview(exam, students, opticals));
    }

    // ==================== NOT DEĞİŞİKLİK GEÇMİŞİ ====================

    public async Task<ServiceResult<IReadOnlyList<ScoreChangeDto>>> GetScoreChangesAsync(
        int examId, int? studentId = null, CancellationToken ct = default)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return ServiceResult<IReadOnlyList<ScoreChangeDto>>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var query = db.ScoreChanges.AsNoTracking().Where(c => c.ExamId == examId);
        if (studentId.HasValue)
        {
            query = query.Where(c => c.ExamStudentId == studentId.Value);
        }

        var rows = await query
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id)
            .Select(c => new
            {
                c.Id, c.ExamStudentId, c.ExamStudent.StudentNumber, c.ChangeGroupId, c.Field, c.OldValue, c.NewValue,
                c.Reason, c.ChangedByUserId, c.ChangedAt, c.RevertsGroupId
            })
            .Take(500)
            .ToListAsync(ct);

        var userIds = rows.Where(r => r.ChangedByUserId.HasValue).Select(r => r.ChangedByUserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        IReadOnlyList<ScoreChangeDto> dtos = rows.Select(r => new ScoreChangeDto(
            r.Id, r.ExamStudentId, r.StudentNumber, r.ChangeGroupId, r.Field, ScoreHistory.Label(r.Field),
            r.OldValue, r.NewValue, r.Reason,
            r.ChangedByUserId is int uid && names.TryGetValue(uid, out var n) ? n : null,
            DateTime.SpecifyKind(r.ChangedAt, DateTimeKind.Utc), r.RevertsGroupId.HasValue)).ToList();
        return ServiceResult<IReadOnlyList<ScoreChangeDto>>.Ok(dtos);
    }

    /// <summary>Reverts the most recent change group of the student (the revert itself is logged with its reason).</summary>
    public async Task<ServiceResult<ExamStudentDto>> RevertLastScoreChangeAsync(
        int examId, int studentId, string? reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.Validation, ReasonRequiredMessage, ErrorCodes.ReasonRequired);
        }

        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        var student = await db.ExamStudents.FirstOrDefaultAsync(s => s.Id == studentId && s.ExamId == examId, ct);
        if (exam is null || student is null)
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.NotFound, "Öğrenci kaydı bulunamadı.");
        }

        var last = await db.ScoreChanges.AsNoTracking()
            .Where(c => c.ExamId == examId && c.ExamStudentId == studentId)
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(ct);
        if (last is null)
        {
            return ServiceResult<ExamStudentDto>.Fail(ServiceErrorType.Validation, "Geri alınacak not değişikliği bulunamadı.");
        }

        var group = await db.ScoreChanges.AsNoTracking()
            .Where(c => c.ChangeGroupId == last.ChangeGroupId && c.ExamStudentId == studentId)
            .ToListAsync(ct);

        var tracker = NewTracker(examId, reason, revertsGroupId: last.ChangeGroupId);
        var before = ScoreHistory.Take(student);
        var questionBefore = student.QuestionScoresJson;
        ScoreHistory.ApplyOldValues(student, group);
        QuestionScoreMath.RevertInto(student, group);
        tracker.Track(student, before, questionBefore);
        tracker.Flush("Revert", AuditActions.ScoreChangeReverted);

        await db.SaveChangesAsync(ct);

        var matchedOptical = await db.OpticalRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ExamId == examId && r.MatchedExamStudentId == student.Id, ct);
        return ServiceResult<ExamStudentDto>.Ok(ToStudentDto(student, matchedOptical));
    }

    private ScoreChangeTracker NewTracker(int examId, string reason, Guid? revertsGroupId = null) =>
        new(db, audit, currentUser?.UserId, examId, reason, revertsGroupId);

    /// <summary>Collects field changes of one operation into a single group and writes them with one audit row.</summary>
    private sealed class ScoreChangeTracker(
        AppDbContext db, IAuditLogger? audit, int? userId, int examId, string reason, Guid? revertsGroupId)
    {
        private readonly Guid _groupId = Guid.NewGuid();
        private readonly DateTime _now = DateTime.UtcNow;
        private readonly List<ScoreChange> _rows = [];

        public void Track(ExamStudent student, ScoreHistory.Snapshot before, string? questionScoresBefore = null)
        {
            _rows.AddRange(ScoreHistory.Diff(examId, student, before, _groupId, reason, userId, _now, revertsGroupId));
            if (questionScoresBefore is not null || student.QuestionScoresJson is not null)
            {
                _rows.AddRange(QuestionScoreMath.Diff(examId, student.Id, questionScoresBefore, student.QuestionScoresJson,
                    _groupId, reason, userId, _now, revertsGroupId));
            }
        }

        public void Flush(string operation, string auditAction = AuditActions.ScoreChanged)
        {
            if (_rows.Count == 0)
            {
                return;
            }

            db.ScoreChanges.AddRange(_rows);
            // KVKK: the audit row carries ids and numbers only, no student names.
            audit?.Record(auditAction, nameof(Exam), examId,
                newValues: new
                {
                    operation,
                    changeGroupId = _groupId,
                    students = _rows.Select(r => r.ExamStudentId).Distinct().Count(),
                    changes = _rows.Select(r => new { r.ExamStudentId, r.Field, r.OldValue, r.NewValue })
                },
                reason: reason);
        }
    }

    // ==================== ADIM 5: ÖĞRENME ÇIKTILARI VE TAMAMLAMA ====================

    public async Task<ServiceResult<IReadOnlyList<LearningOutcomeDto>>> GetLearningOutcomesAsync(
        int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Offering).FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<IReadOnlyList<LearningOutcomeDto>>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        return ServiceResult<IReadOnlyList<LearningOutcomeDto>>.Ok(
            await LoadOutcomesAsync(examId, exam.Offering.LearningOutcomeSetId, ct));
    }

    private async Task<List<LearningOutcomeDto>> LoadOutcomesAsync(int examId, int? outcomeSetId, CancellationToken ct)
    {
        if (outcomeSetId is null) return [];
        var outcomes = await db.LearningOutcomes.AsNoTracking()
            .Where(o => o.LearningOutcomeSetId == outcomeSetId)
            .OrderBy(o => o.OrderNo)
            .ToListAsync(ct);
        var mappings = await db.ExamOutcomeMappings.AsNoTracking()
            .Where(m => m.ExamId == examId)
            .ToDictionaryAsync(m => m.LearningOutcomeId, ct);
        var questionsByOutcome = outcomes.ToDictionary(o => o.Id,
            o => mappings.TryGetValue(o.Id, out var m) ? DeserializeQuestionNumbers(m.MappedQuestionNumbersJson) : []);
        var links = OutcomeLinks.Resolve(outcomes
            .Select(o => (o.Id, questionsByOutcome[o.Id], mappings.TryGetValue(o.Id, out var m) ? m.QuestionLinksJson : null))
            .ToList());
        return outcomes.Select(o => new LearningOutcomeDto(
            o.Id, o.Code, o.OrderNo, o.Description, questionsByOutcome[o.Id], links[o.Id])).ToList();
    }

    public async Task<ServiceResult<ExamSummaryDto>> CompleteExamAsync(
        int examId, CompleteExamRequest request, CancellationToken ct = default)
    {
        if (await db.OpticalRecords.AnyAsync(r => r.ExamId == examId && r.MatchType == MatchType.FuzzyPending, ct))
        {
            return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation, PendingMatchesMessage);
        }

        var exam = await db.Exams
            .Include(e => e.Offering).ThenInclude(o => o.Course).Include(e => e.Offering).ThenInclude(o => o.Term)
            .FirstOrDefaultAsync(e => e.Id == examId, ct);

        if (exam is null)
        {
            return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        if (request.LearningOutcomes is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined })
        {
            return ServiceResult<ExamSummaryDto>.Fail(
                ServiceErrorType.Validation,
                "Öğrenme çıktısı metinleri sınavda değiştirilemez; yalnızca soru eşlemesi gönderilebilir.");
        }

        if (request.QuestionCount is >= 1 and <= 200)
        {
            exam.QuestionCount = request.QuestionCount.Value;
        }

        if (request.OutcomeMappings is not null)
        {
            if (request.OutcomeMappings.Any(m => m is null || m.MappedQuestionNumbers is null))
            {
                return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation, "Geçersiz soru eşlemesi.");
            }

            if (request.OutcomeMappings.Select(m => m.LearningOutcomeId).Distinct().Count() != request.OutcomeMappings.Count)
            {
                return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation, "Aynı öğrenme çıktısı birden fazla kez gönderildi.");
            }

            var allowedIds = exam.Offering.LearningOutcomeSetId is int setId
                ? (await db.LearningOutcomes.Where(o => o.LearningOutcomeSetId == setId).Select(o => o.Id).ToListAsync(ct)).ToHashSet()
                : [];

            foreach (var mapping in request.OutcomeMappings)
            {
                if (!allowedIds.Contains(mapping.LearningOutcomeId))
                {
                    return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation,
                        "Öğrenme çıktısı bu ders açılışının çıktı sürümüne ait değil.");
                }

                var invalidQuestions = mapping.MappedQuestionNumbers.Where(q => q < 1 || q > exam.QuestionCount).ToList();
                if (invalidQuestions.Count > 0)
                {
                    return ServiceResult<ExamSummaryDto>.Fail(
                        ServiceErrorType.Validation,
                        $"Öğrenme çıktısı için geçersiz soru numaraları ({string.Join(", ", invalidQuestions)}). Soru numaraları 1..{exam.QuestionCount} aralığında olmalıdır.");
                }
            }

            if (OutcomeLinks.Validate(request.OutcomeMappings) is { } shareError)
            {
                return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation, shareError);
            }

            db.ExamOutcomeMappings.RemoveRange(await db.ExamOutcomeMappings.Where(m => m.ExamId == examId).ToListAsync(ct));
            db.ExamOutcomeMappings.AddRange(request.OutcomeMappings.Select(m => new ExamOutcomeMapping
            {
                ExamId = examId,
                LearningOutcomeId = m.LearningOutcomeId,
                MappedQuestionNumbersJson = JsonSerializer.Serialize(m.MappedQuestionNumbers.Distinct().OrderBy(x => x).ToList(), JsonOptions),
                QuestionLinksJson = OutcomeLinks.Serialize(m.QuestionLinks, m.MappedQuestionNumbers)
            }));
        }

        var students = await db.ExamStudents.Where(s => s.ExamId == examId).ToListAsync(ct);
        var opticals = await db.OpticalRecords.Where(r => r.ExamId == examId).ToListAsync(ct);
        var questions = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).ToListAsync(ct);

        if (students.Count > 0 && (questions.Count > 0 || exam.EvaluationType == EvaluationType.OpenEnded))
        {
            RecalculateScoresInMemory(exam, students, opticals, questions);
        }

        exam.CurrentStep = 5;
        exam.IsCompleted = true;
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Sınav {ExamId} ({ExamType}) tamamlandı.", exam.Id, exam.ExamType);

        int matchedCount = opticals.Count(OpticalMarks.IsScoringMatch);
        int unmatchedCount = opticals.Count(r => !OpticalMarks.IsAnswerKeyRow(r)) - matchedCount;

        return ServiceResult<ExamSummaryDto>.Ok(new ExamSummaryDto(
            exam.Id,
            exam.OfferingId,
            exam.Offering.Course.CourseCode,
            exam.Offering.Course.CourseName,
            exam.Offering.Term.AcademicYear,
            exam.ExamType,
            exam.EvaluationType,
            exam.MaxScore,
            exam.QuestionCount,
            exam.BookletCount,
            exam.DistributePointsDynamically,
            exam.AllowMultipleCorrectOptions,
            exam.CurrentStep,
            exam.IsCompleted,
            students.Count,
            opticals.Count,
            matchedCount,
            unmatchedCount,
            questions.Count,
            exam.AnswerKeyApprovedAt != null,
            exam.BookletCount <= 1 || exam.BookletMappingConfirmedAt != null));
    }

    // ==================== SINAV ANALİZ RAPORU VE EXCEL ÇIKTISI ====================

    public async Task<ServiceResult<ExamAnalysisResponse>> GetExamAnalysisAsync(
        int examId, int? studentId = null, string? studentNumber = null, CancellationToken ct = default)
    {
        var exam = await db.Exams
            .AsNoTracking()
            .Include(e => e.Offering).ThenInclude(o => o.Course).Include(e => e.Offering).ThenInclude(o => o.Term)
            .FirstOrDefaultAsync(e => e.Id == examId, ct);

        if (exam is null)
        {
            return ServiceResult<ExamAnalysisResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .AsNoTracking()
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var opticals = await db.OpticalRecords
            .AsNoTracking()
            .Where(r => r.ExamId == examId)
            .ToListAsync(ct);

        var questions = await db.ExamQuestions
            .AsNoTracking()
            .Where(q => q.ExamId == examId)
            .OrderBy(q => q.BookletType)
            .ThenBy(q => q.QuestionNumber)
            .ToListAsync(ct);

        var learningOutcomes = (await LoadOutcomesAsync(exam.Id, exam.Offering.LearningOutcomeSetId, ct))
            .Select(o => new OutcomeWithMapping(o.Id, o.Description, o.MappedQuestionNumbers, o.QuestionLinks))
            .ToList();

        var thresholds = await db.AssessmentPlans.AsNoTracking()
            .Where(p => p.OfferingId == exam.OfferingId)
            .Select(p => new { p.PassThreshold, p.OutcomeSuccessThreshold })
            .FirstOrDefaultAsync(ct);
        var rule = thresholds is null
            ? await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).Select(r => new { r.PassThreshold, r.OutcomeSuccessThreshold }).FirstOrDefaultAsync(ct)
            : null;
        decimal pass = thresholds?.PassThreshold ?? rule?.PassThreshold ?? 50;
        decimal outcome = thresholds?.OutcomeSuccessThreshold ?? rule?.OutcomeSuccessThreshold ?? 50;

        var analysis = BuildExamAnalysis(exam, students, opticals, questions, learningOutcomes, studentId, studentNumber, pass, outcome)
            with { PassThreshold = pass, OutcomeSuccessThreshold = outcome };
        return ServiceResult<ExamAnalysisResponse>.Ok(analysis);
    }

    public async Task<ServiceResult<(byte[] Content, string FileName)>> ExportExamAnalysisExcelAsync(
        int examId, CancellationToken ct = default)
    {
        var analysisResult = await GetExamAnalysisAsync(examId, null, null, ct);
        if (!analysisResult.IsSuccess)
        {
            return ServiceResult<(byte[] Content, string FileName)>.Fail(analysisResult.ErrorType!.Value, analysisResult.Error!);
        }

        var report = analysisResult.Value!;
        var trCulture = new System.Globalization.CultureInfo("tr-TR");
        using var workbook = new XLWorkbook();

        // =========================================================================
        // 1. Sayfa: SINAV BAŞARISI ANALİZ VE DEĞERLENDİRME FORMU (TF-BM-SBA-01)
        // =========================================================================
        var formSheet = workbook.Worksheets.Add("Sınav Değerlendirme Formu");
        formSheet.Style.Font.FontName = "Calibri";
        formSheet.Style.Font.FontSize = 9.5;

        int qCount = Math.Max(1, report.Questions.Count);
        int tableLastCol = 4 + qCount;
        int headerLastCol = Math.Max(tableLastCol, 14);

        // Sütun genişlikleri
        formSheet.Column(1).Width = 5.0;   // SN
        formSheet.Column(2).Width = 13.5;  // ÖĞR. NO
        formSheet.Column(3).Width = 28.0;  // ÖĞRENCİ ADI SOYADI
        formSheet.Column(4).Width = 8.5;   // PUAN
        for (int c = 5; c <= headerLastCol; c++)
        {
            formSheet.Column(c).Width = 5.5; // S1..SN
        }

        for (int r = 1; r <= 5; r++)
        {
            formSheet.Row(r).Height = 18.0;
        }

        // --- Sol Üst: Selçuk Üniversitesi Logosu + Fakülte Başlığı (A1:C5) ---
        var logoTopRange = formSheet.Range(1, 1, 3, 3).Merge();
        logoTopRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        logoTopRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var logoTextRange = formSheet.Range(4, 1, 5, 3).Merge();
        logoTextRange.Value = $"SELÇUK ÜNİVERSİTESİ{Environment.NewLine}TEKNOLOJİ FAKÜLTESİ";
        logoTextRange.Style.Font.FontName = "Times New Roman";
        logoTextRange.Style.Font.Bold = true;
        logoTextRange.Style.Font.FontSize = 10;
        logoTextRange.Style.Alignment.WrapText = true;
        logoTextRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        logoTextRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var leftHeaderBox = formSheet.Range(1, 1, 5, 3);
        leftHeaderBox.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        try
        {
            using var logoStream = new MemoryStream(CreateSelcukLogoPngBytes());
            formSheet.AddPicture(logoStream)
                .MoveTo(formSheet.Cell(1, 2), 20, 2)
                .WithSize(56, 56);
        }
        catch
        {
            // Görüntü eklenemezse metin başlığı korunur
        }

        // --- Sağ Üst: Doküman Bilgi Kutusu (TF-BM-SBA-01) ---
        int docLabelStartCol = Math.Max(8, headerLastCol - 7);
        int docLabelEndCol = docLabelStartCol + 3;
        int docValStartCol = docLabelEndCol + 1;

        var docRows = new (int RowStart, int RowEnd, string Label, string Value)[]
        {
            (1, 1, "Doküman No:", "TF-BM-SBA-01"),
            (2, 2, "Revizyon Tarihi:", "17.04.2017"),
            (3, 3, "Revizyon No:", "05"),
            (4, 5, "Sayfa No:", "")
        };

        foreach (var (rStart, rEnd, label, val) in docRows)
        {
            var lblRange = formSheet.Range(rStart, docLabelStartCol, rEnd, docLabelEndCol).Merge();
            lblRange.Value = label;
            lblRange.Style.Font.FontSize = 9;
            lblRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            lblRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            lblRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

            var valRange = formSheet.Range(rStart, docValStartCol, rEnd, headerLastCol).Merge();
            valRange.Value = val;
            valRange.Style.Font.FontSize = 9;
            valRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            valRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            valRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        // --- Orta Üst: T.C. / SELÇUK ÜNİVERSİTESİ / BÖLÜM / DERS / FORM BAŞLIĞI ---
        int centerStartCol = 4;
        int centerEndCol = docLabelStartCol - 1;
        string courseTitleLine = report.CourseName.Contains("DERSİ", StringComparison.OrdinalIgnoreCase)
            ? report.CourseName
            : $"{report.CourseName} (NÖ+İÖ) DERSİ";

        var centerLines = new[]
        {
            "T.C.",
            "SELÇUK ÜNİVERSİTESİ",
            "BİLGİSAYAR MÜHENDİSLİĞİ BÖLÜMÜ",
            courseTitleLine,
            "SINAV BAŞARISI ANALİZ VE DEĞERLENDİRME FORMU"
        };

        for (int i = 0; i < centerLines.Length; i++)
        {
            int r = i + 1;
            var cRange = formSheet.Range(r, centerStartCol, r, centerEndCol).Merge();
            cRange.Value = centerLines[i];
            cRange.Style.Font.Bold = true;
            cRange.Style.Font.FontSize = 10.5;
            cRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        formSheet.Range(1, centerStartCol, 5, centerEndCol).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        // Satır 6: Boşluk
        formSheet.Row(6).Height = 9.0;

        // --- Satır 7: SORULARA GÖRE ORT. PUANLAR ---
        formSheet.Row(7).Height = 22.0;
        var avgLabelRange = formSheet.Range(7, 1, 7, 3).Merge();
        avgLabelRange.Value = "SORULARA GÖRE ORT. PUANLAR";
        avgLabelRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#9E9E9E");
        avgLabelRange.Style.Font.Bold = true;
        avgLabelRange.Style.Font.FontColor = XLColor.White;
        avgLabelRange.Style.Font.FontSize = 10;
        avgLabelRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        avgLabelRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        avgLabelRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        var totalAvgCell = formSheet.Cell(7, 4);
        totalAvgCell.Value = report.AverageScore;
        totalAvgCell.Style.NumberFormat.Format = "0.00";
        totalAvgCell.Style.Font.Bold = true;
        totalAvgCell.Style.Font.FontSize = 9.5;
        totalAvgCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        totalAvgCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        totalAvgCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        var participatingStudents = report.Students
            .Where(s => s.FinalExamScore != -1m)
            .ToList();

        for (int qNo = 1; qNo <= qCount; qNo++)
        {
            decimal qAvg = 0m;
            if (participatingStudents.Count > 0)
            {
                decimal qSum = participatingStudents.Sum(st =>
                    st.Answers.FirstOrDefault(a => a.QuestionNumber == qNo)?.EarnedPoints ?? 0m);
                qAvg = Math.Round(qSum / participatingStudents.Count, 2, MidpointRounding.AwayFromZero);
            }

            var qAvgCell = formSheet.Cell(7, 4 + qNo);
            qAvgCell.Value = qAvg;
            qAvgCell.Style.NumberFormat.Format = "0.00";
            qAvgCell.Style.Font.Bold = true;
            qAvgCell.Style.Font.FontSize = 9;
            qAvgCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            qAvgCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            qAvgCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        // Satır 8: Boşluk
        formSheet.Row(8).Height = 9.0;

        // --- Satır 9: Tablo Başlıkları (SN | ÖĞR. NO | ÖĞRENCİ ADI SOYADI | PUAN | S1..SN) ---
        formSheet.Row(9).Height = 22.0;
        formSheet.Cell(9, 1).Value = "SN";
        formSheet.Cell(9, 2).Value = "ÖĞR. NO";
        formSheet.Cell(9, 3).Value = "ÖĞRENCİ ADI SOYADI";
        formSheet.Cell(9, 4).Value = "PUAN";
        for (int qNo = 1; qNo <= qCount; qNo++)
        {
            formSheet.Cell(9, 4 + qNo).Value = $"S{qNo}";
        }

        var tableHeaderRange = formSheet.Range(9, 1, 9, tableLastCol);
        tableHeaderRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#9E9E9E");
        tableHeaderRange.Style.Font.Bold = true;
        tableHeaderRange.Style.Font.FontColor = XLColor.White;
        tableHeaderRange.Style.Font.FontSize = 9.5;
        tableHeaderRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        tableHeaderRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        tableHeaderRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tableHeaderRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        // --- Satır 10+: Öğrenci Satırları (Puana göre azalan, sonra Öğrenci No artan) ---
        var orderedStudents = report.Students
            .OrderByDescending(s => s.FinalExamScore)
            .ThenBy(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int formRow = 10;
        for (int idx = 0; idx < orderedStudents.Count; idx++)
        {
            var s = orderedStudents[idx];
            bool isAbsent = s.FinalExamScore == -1m;
            formSheet.Row(formRow).Height = 18.0;

            var snCell = formSheet.Cell(formRow, 1);
            snCell.Value = idx + 1;
            snCell.Style.Font.Bold = true;
            snCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var noCell = formSheet.Cell(formRow, 2);
            noCell.Value = s.StudentNumber;
            noCell.Style.Font.Bold = true;
            noCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var nameCell = formSheet.Cell(formRow, 3);
            nameCell.Value = (s.FullName ?? string.Empty).ToUpper(trCulture);
            nameCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

            var scoreCell = formSheet.Cell(formRow, 4);
            scoreCell.Value = s.FinalExamScore;
            scoreCell.Style.NumberFormat.Format = s.FinalExamScore == Math.Truncate(s.FinalExamScore) ? "0" : "0.00";
            scoreCell.Style.Font.Bold = true;
            scoreCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var answersByNo = s.Answers.ToDictionary(a => a.QuestionNumber);
            for (int qNo = 1; qNo <= qCount; qNo++)
            {
                decimal earned = isAbsent
                    ? 0m
                    : (answersByNo.TryGetValue(qNo, out var ans) ? ans.EarnedPoints : 0m);

                var qCell = formSheet.Cell(formRow, 4 + qNo);
                qCell.Value = earned;
                qCell.Style.NumberFormat.Format = earned == Math.Truncate(earned) ? "0" : "0.00";
                qCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                if (earned > 0m)
                {
                    qCell.Style.Font.Bold = true;
                    qCell.Style.Font.FontColor = XLColor.Black;
                }
                else
                {
                    qCell.Style.Font.Italic = true;
                    qCell.Style.Font.FontColor = XLColor.FromHtml("#1F4E79");
                }
            }

            var rowRange = formSheet.Range(formRow, 1, formRow, tableLastCol);
            rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            rowRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            rowRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

            formRow++;
        }

        // =========================================================================
        // 2. Sayfa: Genel Özet ve İstatistikler
        // =========================================================================
        var summarySheet = workbook.Worksheets.Add("Genel Özet");
        summarySheet.Cell(1, 1).Value = "Selçuk Üniversitesi — Sınav Analiz Raporu";
        summarySheet.Cell(1, 1).Style.Font.Bold = true;
        summarySheet.Cell(1, 1).Style.Font.FontSize = 14;

        var metaRows = new (string Key, object Value)[]
        {
            ("Ders Kodu", report.CourseCode),
            ("Ders Adı", report.CourseName),
            ("Akademik Yıl", report.AcademicYear),
            ("Sınav Türü", FormatExamTypeTurkish(report.ExamType)),
            ("Toplam Öğrenci Sayısı", report.TotalStudents),
            ("Sınava Katılan Öğrenci", report.ParticipatedStudents),
            ("Ortalama Puan", report.AverageScore),
            ("Başarı Oranı (%)", report.SuccessRate),
            ("Medyan", report.MedianScore),
            ("Standart Sapma (Örneklem)", report.StandardDeviation),
            ("Minimum Puan", report.MinScore),
            ("Maksimum Puan", report.MaxScoreAchieved)
        };

        int rowIdx = 3;
        foreach (var (key, val) in metaRows)
        {
            summarySheet.Cell(rowIdx, 1).Value = key;
            summarySheet.Cell(rowIdx, 1).Style.Font.Bold = true;
            summarySheet.Cell(rowIdx, 2).Value = XLCellValue.FromObject(val);
            rowIdx++;
        }

        rowIdx += 2;
        summarySheet.Cell(rowIdx, 1).Value = "Puan Aralığı (Histogram)";
        summarySheet.Cell(rowIdx, 2).Value = "Öğrenci Sayısı";
        summarySheet.Cell(rowIdx, 3).Value = "Oran (%)";
        summarySheet.Range(rowIdx, 1, rowIdx, 3).Style.Font.Bold = true;
        rowIdx++;

        foreach (var bucket in report.Histogram)
        {
            summarySheet.Cell(rowIdx, 1).Value = bucket.Label;
            summarySheet.Cell(rowIdx, 2).Value = bucket.Count;
            summarySheet.Cell(rowIdx, 3).Value = bucket.Percentage;
            rowIdx++;
        }

        if (report.LearningOutcomes.Count > 0)
        {
            rowIdx += 2;
            summarySheet.Cell(rowIdx, 1).Value = "Öğrenme Çıktısı";
            summarySheet.Cell(rowIdx, 2).Value = "İlgili Sorular";
            summarySheet.Cell(rowIdx, 3).Value = "Başarı Oranı (%)";
            summarySheet.Range(rowIdx, 1, rowIdx, 3).Style.Font.Bold = true;
            rowIdx++;

            foreach (var lo in report.LearningOutcomes)
            {
                summarySheet.Cell(rowIdx, 1).Value = lo.Description;
                summarySheet.Cell(rowIdx, 2).Value = string.Join(", ", lo.MappedQuestionNumbers);
                summarySheet.Cell(rowIdx, 3).Value = lo.SuccessRate;
                rowIdx++;
            }
        }

        summarySheet.Columns().AdjustToContents();

        // =========================================================================
        // 3. Sayfa: Soru Analizi
        // =========================================================================
        var questionSheet = workbook.Worksheets.Add("Soru Analizi");
        var qHeaders = new[]
        {
            "Soru No", "Doğru Şık(lar)", "Puan Değeri", "Doğru Sayısı", "Yanlış Sayısı", "Boş Sayısı",
            "Doğruluk Oranı (%)", "A (%)", "B (%)", "C (%)", "D (%)", "E (%)", "Boş (%)", "Çift İşaret",
            "Güçlük (p)", "Ayırt Edicilik (D)", "Madde Yorumu"
        };

        for (int c = 0; c < qHeaders.Length; c++)
        {
            questionSheet.Cell(1, c + 1).Value = qHeaders[c];
        }
        questionSheet.Range(1, 1, 1, qHeaders.Length).Style.Font.Bold = true;

        int qRow = 2;
        foreach (var q in report.Questions)
        {
            var dist = q.OptionDistribution.ToDictionary(d => d.Option, d => d.Percentage, StringComparer.OrdinalIgnoreCase);
            questionSheet.Cell(qRow, 1).Value = q.QuestionNumber;
            questionSheet.Cell(qRow, 2).Value = q.CorrectOptions;
            questionSheet.Cell(qRow, 3).Value = q.PointValue;
            questionSheet.Cell(qRow, 4).Value = q.CorrectCount;
            questionSheet.Cell(qRow, 5).Value = q.IncorrectCount;
            questionSheet.Cell(qRow, 6).Value = q.EmptyCount;
            questionSheet.Cell(qRow, 7).Value = q.AccuracyRate;
            questionSheet.Cell(qRow, 8).Value = dist.GetValueOrDefault("A");
            questionSheet.Cell(qRow, 9).Value = dist.GetValueOrDefault("B");
            questionSheet.Cell(qRow, 10).Value = dist.GetValueOrDefault("C");
            questionSheet.Cell(qRow, 11).Value = dist.GetValueOrDefault("D");
            questionSheet.Cell(qRow, 12).Value = dist.GetValueOrDefault("E");
            questionSheet.Cell(qRow, 13).Value = dist.GetValueOrDefault("Boş");
            questionSheet.Cell(qRow, 14).Value = q.MultiMarkCount;
            if (q.DifficultyIndex is { } pIdx) questionSheet.Cell(qRow, 15).Value = pIdx;
            if (q.DiscriminationIndex is { } dIdx) questionSheet.Cell(qRow, 16).Value = dIdx;
            questionSheet.Cell(qRow, 17).Value = q.ItemQuality ?? string.Empty;
            qRow++;
        }

        questionSheet.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var fileName = $"{report.CourseCode}_{report.ExamType}_Sinav_Basarisi_Analiz_ve_Degerlendirme_Formu.xlsx";
        return ServiceResult<(byte[] Content, string FileName)>.Ok((ms.ToArray(), fileName));
    }

    // ==================== DÖNEM DEĞERLENDİRME (HARF NOTU) ====================

    public async Task<ServiceResult<TermEvaluationResponse>> GetTermEvaluationAsync(
        int offeringId, CancellationToken ct = default)
    {
        var offering = await db.CourseOfferings
            .AsNoTracking()
            .Include(o => o.Course)
            .Include(o => o.Term)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);

        if (offering is null)
        {
            return ServiceResult<TermEvaluationResponse>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var completedExams = await db.Exams
            .AsNoTracking()
            .Include(e => e.Students)
            .Where(e => e.OfferingId == offeringId)
            .ToListAsync(ct);

        var midtermExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Midterm);
        var finalExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Final);
        var makeupExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Makeup);

        bool canEvaluate = completedExams.Count >= 2;
        if (!canEvaluate)
        {
            return ServiceResult<TermEvaluationResponse>.Fail(
                ServiceErrorType.Validation,
                "Dönem Değerlendirme için derste en az 2 sınavın (Vize + Final veya Vize + Bütünleme) tamamlanmış olması gerekir.");
        }

        var gradingRule = await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct)
            ?? new GradingRule
            {
                SchemeName = GradingDefaults.SchemeName,
                MidtermWeight = GradingDefaults.MidtermWeight,
                FinalWeight = GradingDefaults.FinalWeight,
                MakeupWeight = GradingDefaults.FinalWeight,
                LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges)
            };

        var ranges = GradingDefaults.Deserialize(gradingRule.LetterGradeRangesJson);
        if (ranges.Count == 0)
        {
            ranges = GradingDefaults.LetterGradeRanges;
        }

        var evaluation = BuildTermEvaluation(offering, midtermExam, finalExam, makeupExam, gradingRule.MidtermWeight, gradingRule.FinalWeight, ranges);
        return ServiceResult<TermEvaluationResponse>.Ok(evaluation);
    }

    public async Task<ServiceResult<(byte[] Content, string FileName)>> ExportTermEvaluationExcelAsync(
        int offeringId, CancellationToken ct = default)
    {
        var evalResult = await GetTermEvaluationAsync(offeringId, ct);
        if (!evalResult.IsSuccess)
        {
            return ServiceResult<(byte[] Content, string FileName)>.Fail(evalResult.ErrorType!.Value, evalResult.Error!);
        }

        var eval = evalResult.Value!;
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Dönem Değerlendirme");

        var headers = new[]
        {
            "Öğrenci No", "Ad Soyad", $"Vize (%{eval.MidtermWeight})", $"Final (%{eval.FinalWeight})",
            $"Bütünleme (%{eval.MakeupWeight})", "Esas Final", "Dönem Sonu Puanı", "Harf Notu", "Durum"
        };

        for (int c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }
        sheet.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;

        int row = 2;
        foreach (var s in eval.Students)
        {
            sheet.Cell(row, 1).Value = s.StudentNumber;
            sheet.Cell(row, 2).Value = s.FullName;
            sheet.Cell(row, 3).Value = s.MidtermScore.HasValue ? s.MidtermScore.Value : "-";
            sheet.Cell(row, 4).Value = s.FinalScore.HasValue ? s.FinalScore.Value : "-";
            sheet.Cell(row, 5).Value = s.MakeupScore.HasValue ? s.MakeupScore.Value : "-";
            sheet.Cell(row, 6).Value = s.EffectiveFinalScore;
            sheet.Cell(row, 7).Value = s.TermScore;
            sheet.Cell(row, 8).Value = s.LetterGrade;
            sheet.Cell(row, 9).Value = s.Status;
            row++;
        }

        sheet.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var fileName = $"{eval.CourseCode}_{eval.AcademicYear}_Donem_Degerlendirme.xlsx";
        return ServiceResult<(byte[] Content, string FileName)>.Ok((ms.ToArray(), fileName));
    }

    // ==================== SAF HESAPLAMA YARDIMCILARI ====================

    public static void RecalculateScoresInMemory(
        Exam exam,
        IReadOnlyList<ExamStudent> students,
        IReadOnlyList<OpticalRecord> opticals,
        IReadOnlyList<ExamQuestion> questions)
    {
        var questionsByBooklet = questions
            .GroupBy(q => q.BookletType.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(q => q.QuestionNumber).ToList(),
                StringComparer.OrdinalIgnoreCase);

        var opticalByStudentId = opticals
            .Where(OpticalMarks.IsScoringMatch)
            .GroupBy(r => r.MatchedExamStudentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        // Students that only have a pending (unconfirmed) proposal are left unscored.
        var pendingStudentIds = opticals
            .Where(r => r.MatchType == MatchType.FuzzyPending && r.MatchedExamStudentId.HasValue)
            .Select(r => r.MatchedExamStudentId!.Value)
            .ToHashSet();

        foreach (var student in students)
        {
            if (!opticalByStudentId.ContainsKey(student.Id) && pendingStudentIds.Contains(student.Id))
            {
                student.RawScore = null;
                student.FinalExamScore = null;
                continue;
            }

            if (exam.EvaluationType != EvaluationType.OpenEnded || questionsByBooklet.Count > 0)
            {
                if (opticalByStudentId.TryGetValue(student.Id, out var record))
                {
                    var bookletKey = (record.BookletType ?? "A").Trim().ToUpperInvariant();
                    if (!questionsByBooklet.TryGetValue(bookletKey, out var bookletQuestions))
                    {
                        questionsByBooklet.TryGetValue("A", out bookletQuestions);
                        bookletQuestions ??= questionsByBooklet.Values.FirstOrDefault() ?? [];
                    }

                    decimal raw = 0m;
                    var classicScores = exam.EvaluationType == EvaluationType.Mixed ? QuestionScoreMath.Parse(student.QuestionScoresJson) : null;
                    foreach (var q in bookletQuestions)
                    {
                        if (q.IsOpenEnded && !q.IsCancelled)
                        {
                            // Karma sınav: klasik sorunun puanı öğrenci listesindeki "Soru N" sütunundan (soru puanıyla sınırlı).
                            raw += Math.Clamp(classicScores?.GetValueOrDefault(q.QuestionNumber) ?? 0m, 0m, q.PointValue);
                            continue;
                        }

                        var given = GetAnswerAt(record.RawAnswers, q.QuestionNumber);
                        // İptal soru: full points for everyone, whatever was marked.
                        if (q.IsCancelled || (!string.IsNullOrEmpty(given) && IsOptionCorrect(given, q.CorrectOptions)))
                        {
                            raw += q.PointValue;
                        }
                    }

                    student.RawScore = ClampScore(raw, exam.MaxScore);
                }
                else if (student.RawScore == -1m || student.FinalExamScore == -1m)
                {
                    student.RawScore = -1m;
                    student.FinalExamScore = -1m;
                    continue;
                }
                else
                {
                    student.RawScore ??= 0m;
                }
            }
            else if (student.RawScore == -1m || student.FinalExamScore == -1m)
            {
                student.RawScore = -1m;
                student.FinalExamScore = -1m;
                continue;
            }

            student.FinalExamScore = ComputeFinalExamScore(student, exam.MaxScore);
        }
    }

    public static ExamAnalysisResponse BuildExamAnalysis(
        Exam exam,
        IReadOnlyList<ExamStudent> students,
        IReadOnlyList<OpticalRecord> opticals,
        IReadOnlyList<ExamQuestion> questions,
        IReadOnlyList<OutcomeWithMapping> learningOutcomes,
        int? selectedStudentId = null,
        string? selectedStudentNumber = null,
        decimal passThresholdPercent = 50m,
        decimal outcomeThresholdPercent = 50m)
    {
        var questionsByBooklet = questions
            .GroupBy(q => q.BookletType.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(q => q.QuestionNumber).ToList(),
                StringComparer.OrdinalIgnoreCase);

        questionsByBooklet.TryGetValue("A", out var primaryBookletQuestions);
        primaryBookletQuestions ??= questionsByBooklet.Values.FirstOrDefault() ?? [];
        var primaryByNo = primaryBookletQuestions.ToDictionary(q => q.QuestionNumber);

        var opticalByStudentId = opticals
            .Where(OpticalMarks.IsScoringMatch)
            .GroupBy(r => r.MatchedExamStudentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var studentDetails = new List<StudentExamDetailDto>(students.Count);

        // Soru bazlı sayaçlar (1..QuestionCount)
        var qCorrectCounts = new int[exam.QuestionCount + 1];
        var qIncorrectCounts = new int[exam.QuestionCount + 1];
        var qEmptyCounts = new int[exam.QuestionCount + 1];
        var qMultiCounts = new int[exam.QuestionCount + 1];
        var qOptionCounts = new Dictionary<string, int>[exam.QuestionCount + 1];
        for (int qNo = 1; qNo <= exam.QuestionCount; qNo++)
        {
            qOptionCounts[qNo] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["A"] = 0,
                ["B"] = 0,
                ["C"] = 0,
                ["D"] = 0,
                ["E"] = 0,
                ["Boş"] = 0
            };
        }

        int participatedCount = 0;

        // Madde analizi (güçlük / ayırt edicilik) için öğrenci × soru başarı oranı matrisi (A numarasına göre, iptal hariç).
        var itemMatrix = new List<(decimal Total, Dictionary<int, decimal> Ratios)>(students.Count);

        foreach (var student in students)
        {
            var itemRatios = new Dictionary<int, decimal>();
            opticalByStudentId.TryGetValue(student.Id, out var record);
            bool hasOptical = record is not null;
            bool isAbsent = !hasOptical && (student.RawScore == -1m || student.FinalExamScore == -1m);
            if (!isAbsent && (hasOptical || student.RawScore.HasValue))
            {
                participatedCount++;
            }

            IReadOnlyList<ExamQuestion> studentQuestions = primaryBookletQuestions;
            if (record is not null &&
                questionsByBooklet.TryGetValue((record.BookletType ?? "A").Trim().ToUpperInvariant(), out var bq))
            {
                studentQuestions = bq;
            }

            var studentQuestionByNo = studentQuestions.ToDictionary(q => q.QuestionNumber);
            var studentQuestionScores = exam.EvaluationType is EvaluationType.OpenEnded or EvaluationType.Mixed
                ? QuestionScoreMath.Parse(student.QuestionScoresJson)
                : [];
            var answerDtos = new List<StudentQuestionAnswerDto>(exam.QuestionCount);
            int correctCount = 0;
            int incorrectCount = 0;
            int emptyCount = 0;
            int multiCount = 0;
            decimal computedRaw = 0m;

            for (int qNo = 1; qNo <= exam.QuestionCount; qNo++)
            {
                studentQuestionByNo.TryGetValue(qNo, out var qDef);
                // Kitapçıklar arası eşleştirme: sayaçlar A kitapçığındaki karşılığa (tek soru) yazılır.
                int canon = BookletMapping.Canonical(qDef, qNo, exam.QuestionCount);
                var maxPoints = qDef?.PointValue ?? Math.Round(exam.MaxScore / Math.Max(1, exam.QuestionCount), 3);
                var correctOptions = qDef?.CorrectOptions ?? "A";

                if (exam.EvaluationType == EvaluationType.OpenEnded && record is null)
                {
                    if (isAbsent)
                    {
                        emptyCount++;
                        answerDtos.Add(new StudentQuestionAnswerDto(
                            qNo,
                            "Girmedi",
                            "-",
                            false,
                            true,
                            0m,
                            Math.Round(maxPoints, 2, MidpointRounding.AwayFromZero),
                            IsOpenEnded: true));
                    }
                    else
                    {
                        decimal qEarned;
                        bool qPass;
                        if (studentQuestionScores.TryGetValue(qNo, out var entered))
                        {
                            // Real per-question points from the classic exam list.
                            qEarned = Math.Round(entered, 2, MidpointRounding.AwayFromZero);
                            qPass = maxPoints > 0m && entered >= maxPoints * 0.5m;
                        }
                        else
                        {
                            // Only a total is known: each question is estimated from the student's overall ratio.
                            decimal stFinal = ClampScore(
                                student.FinalExamScore ?? ((student.RawScore ?? 0m) + student.ProjectScore + student.BonusScore + student.ManualAdjustment),
                                exam.MaxScore);
                            decimal ratio = exam.MaxScore > 0m ? stFinal / exam.MaxScore : 0m;
                            qEarned = Math.Round(maxPoints * ratio, 2, MidpointRounding.AwayFromZero);
                            qPass = ratio >= 0.5m;
                        }
                        if (qPass)
                        {
                            correctCount++;
                            qCorrectCounts[canon]++;
                        }
                        else
                        {
                            incorrectCount++;
                            qIncorrectCounts[canon]++;
                        }

                        computedRaw += qEarned;
                        if (maxPoints > 0m && studentQuestionScores.ContainsKey(qNo))
                        {
                            itemRatios[canon] = Math.Clamp(qEarned / maxPoints, 0m, 1m);
                        }

                        answerDtos.Add(new StudentQuestionAnswerDto(
                            qNo,
                            $"{qEarned:0.##}",
                            "-",
                            qPass,
                            false,
                            qEarned,
                            Math.Round(maxPoints, 2, MidpointRounding.AwayFromZero),
                            IsOpenEnded: true));
                    }

                    continue;
                }

                if (qDef is { IsOpenEnded: true, IsCancelled: false })
                {
                    // Karma sınavın klasik sorusu: soru puanı / tam puan; yarısını alan "başarılı" sayılır.
                    decimal entered = isAbsent ? 0m : Math.Clamp(studentQuestionScores.GetValueOrDefault(qNo), 0m, maxPoints);
                    bool pass = !isAbsent && maxPoints > 0m && entered >= maxPoints * 0.5m;
                    if (!isAbsent)
                    {
                        if (pass) { correctCount++; qCorrectCounts[canon]++; }
                        else { incorrectCount++; qIncorrectCounts[canon]++; }
                        if (maxPoints > 0m) itemRatios[canon] = entered / maxPoints;
                    }

                    computedRaw += entered;
                    answerDtos.Add(new StudentQuestionAnswerDto(qNo, isAbsent ? "Girmedi" : $"{entered:0.##}", "Klasik", pass, isAbsent,
                        Math.Round(entered, 2, MidpointRounding.AwayFromZero), Math.Round(maxPoints, 2, MidpointRounding.AwayFromZero),
                        IsOpenEnded: true));
                    continue;
                }

                var (markKind, given) = record is not null
                    ? OpticalMarks.Classify(record.RawAnswers, qNo)
                    : (MarkKind.Blank, string.Empty);

                bool isMulti = markKind == MarkKind.MultiMark;
                bool isEmpty = markKind == MarkKind.Blank;

                if (qDef?.IsCancelled == true)
                {
                    // İptal soru: full points to everyone, no item-analysis counters.
                    decimal cancelledEarned = isAbsent ? 0m : maxPoints;
                    computedRaw += cancelledEarned;
                    answerDtos.Add(new StudentQuestionAnswerDto(
                        qNo,
                        isMulti ? "Çift" : isEmpty ? "Boş" : given,
                        "İptal",
                        !isAbsent,
                        isEmpty,
                        Math.Round(cancelledEarned, 2, MidpointRounding.AwayFromZero),
                        Math.Round(maxPoints, 2, MidpointRounding.AwayFromZero),
                        isMulti,
                        IsCancelled: true,
                        IsOpenEnded: qDef.IsOpenEnded));
                    continue;
                }

                // A double mark is always wrong: the reader cannot tell which options were marked.
                bool isCorrect = markKind == MarkKind.Option && IsOptionCorrect(given, correctOptions);
                decimal earned = isCorrect ? maxPoints : 0m;
                computedRaw += earned;
                if (!isAbsent && record is not null)
                {
                    itemRatios[canon] = isCorrect ? 1m : 0m;
                }

                if (isMulti)
                {
                    multiCount++;
                    if (!isAbsent)
                    {
                        qMultiCounts[canon]++;
                    }
                }
                else if (isEmpty)
                {
                    emptyCount++;
                    if (!isAbsent)
                    {
                        qEmptyCounts[canon]++;
                        qOptionCounts[canon]["Boş"]++;
                    }
                }
                else
                {
                    if (isCorrect)
                    {
                        correctCount++;
                        if (!isAbsent)
                        {
                            qCorrectCounts[canon]++;
                        }
                    }
                    else
                    {
                        incorrectCount++;
                        if (!isAbsent)
                        {
                            qIncorrectCounts[canon]++;
                        }
                    }

                    if (!isAbsent)
                    {
                        var canonicalGiven = BookletMapping.ToCanonicalOption(qDef, given);
                        if (qOptionCounts[canon].ContainsKey(canonicalGiven))
                        {
                            qOptionCounts[canon][canonicalGiven]++;
                        }
                        else
                        {
                            qOptionCounts[canon][canonicalGiven] = 1;
                        }
                    }
                }

                answerDtos.Add(new StudentQuestionAnswerDto(
                    qNo,
                    isMulti ? "Çift" : isEmpty ? "Boş" : given,
                    correctOptions,
                    isCorrect,
                    isEmpty,
                    Math.Round(earned, 2, MidpointRounding.AwayFromZero),
                    Math.Round(maxPoints, 2, MidpointRounding.AwayFromZero),
                    isMulti));
            }

            decimal rawScore;
            decimal finalScore;
            if (isAbsent)
            {
                rawScore = -1m;
                finalScore = -1m;
            }
            else
            {
                rawScore = student.RawScore ?? ClampScore(computedRaw, exam.MaxScore);
                finalScore = student.FinalExamScore ?? ClampScore(rawScore + student.ProjectScore + student.BonusScore + student.ManualAdjustment, exam.MaxScore);
            }

            if (!isAbsent && itemRatios.Count > 0)
            {
                itemMatrix.Add((finalScore, itemRatios));
            }

            studentDetails.Add(new StudentExamDetailDto(
                student.Id,
                student.StudentNumber,
                student.FullName,
                record?.BookletType,
                record?.MatchType ?? MatchType.Unmatched,
                correctCount,
                incorrectCount,
                emptyCount,
                rawScore,
                student.ProjectScore,
                student.BonusScore,
                student.ManualAdjustment,
                finalScore,
                answerDtos,
                multiCount));
        }

        // İstatistiksel hesaplamalar (-1 / Sınava Girmedi olanlar hiçbir istatistiği etkilemez)
        int totalStudents = studentDetails.Count;
        var scores = studentDetails
            .Where(s => s.FinalExamScore >= 0m)
            .Select(s => s.FinalExamScore)
            .OrderBy(x => x)
            .ToList();
        int evaluatedCount = scores.Count;

        decimal averageScore = 0m;
        decimal successRate = 0m;
        decimal medianScore = 0m;
        decimal stdDev = 0m;
        decimal minScore = 0m;
        decimal maxScoreAchieved = 0m;

        if (evaluatedCount > 0)
        {
            averageScore = Math.Round(scores.Average(), 2, MidpointRounding.AwayFromZero);
            minScore = Math.Round(scores[0], 2, MidpointRounding.AwayFromZero);
            maxScoreAchieved = Math.Round(scores[^1], 2, MidpointRounding.AwayFromZero);

            // Başarı eşiği not politikasından gelir (varsayılan %50); dersin planına kopyalanır.
            decimal passThreshold = exam.MaxScore * passThresholdPercent / 100m;
            int passedCount = scores.Count(x => x >= passThreshold);
            successRate = Math.Round((decimal)passedCount * 100m / evaluatedCount, 2, MidpointRounding.AwayFromZero);

            medianScore = evaluatedCount % 2 == 1
                ? Math.Round(scores[evaluatedCount / 2], 2, MidpointRounding.AwayFromZero)
                : Math.Round((scores[(evaluatedCount / 2) - 1] + scores[evaluatedCount / 2]) / 2m, 2, MidpointRounding.AwayFromZero);

            if (evaluatedCount > 1)
            {
                double mean = (double)scores.Average();
                double sumSq = scores.Sum(x => Math.Pow((double)x - mean, 2));
                stdDev = Math.Round((decimal)Math.Sqrt(sumSq / (evaluatedCount - 1)), 2, MidpointRounding.AwayFromZero);
            }
        }

        // 0-10, 10-20, ..., 90-100 Histogramı
        var histogram = new List<HistogramBucketDto>(10);
        for (int b = 0; b < 10; b++)
        {
            int min = b * 10;
            int max = (b + 1) * 10;
            string label = $"{min}-{max}";

            int count = scores.Count(s => b == 9 ? (s >= min && s <= max) : (s >= min && s < max));
            decimal pct = evaluatedCount > 0
                ? Math.Round((decimal)count * 100m / evaluatedCount, 2, MidpointRounding.AwayFromZero)
                : 0m;

            histogram.Add(new HistogramBucketDto(label, min, max, count, pct));
        }

        var itemStats = ItemAnalysis.Compute(itemMatrix, exam.QuestionCount);

        // Soru bazlı doğruluk ve şık dağılımı
        var questionDtos = new List<QuestionAnalysisDto>(exam.QuestionCount);
        for (int qNo = 1; qNo <= exam.QuestionCount; qNo++)
        {
            primaryByNo.TryGetValue(qNo, out var qDef);
            decimal pointVal = qDef?.PointValue ?? Math.Round(exam.MaxScore / Math.Max(1, exam.QuestionCount), 3);
            string correctOpts = qDef?.CorrectOptions ?? "A";

            int cCount = qCorrectCounts[qNo];
            int iCount = qIncorrectCounts[qNo];
            int eCount = qEmptyCounts[qNo];
            int mCount = qMultiCounts[qNo];
            int denom = cCount + iCount + eCount + mCount;

            decimal accuracy = denom > 0
                ? Math.Round((decimal)cCount * 100m / denom, 2, MidpointRounding.AwayFromZero)
                : 0m;

            var optionDtos = new List<OptionDistributionDto>(6);
            foreach (var opt in StandardOptions)
            {
                int optCount = qOptionCounts[qNo].GetValueOrDefault(opt);
                decimal optPct = denom > 0
                    ? Math.Round((decimal)optCount * 100m / denom, 2, MidpointRounding.AwayFromZero)
                    : 0m;
                optionDtos.Add(new OptionDistributionDto(opt, optCount, optPct, IsOptionCorrect(opt, correctOpts)));
            }

            int emptyOptCount = qOptionCounts[qNo].GetValueOrDefault("Boş");
            decimal emptyOptPct = denom > 0
                ? Math.Round((decimal)emptyOptCount * 100m / denom, 2, MidpointRounding.AwayFromZero)
                : 0m;
            optionDtos.Add(new OptionDistributionDto("Boş", emptyOptCount, emptyOptPct, false));
            decimal multiPct = denom > 0
                ? Math.Round((decimal)mCount * 100m / denom, 2, MidpointRounding.AwayFromZero)
                : 0m;
            optionDtos.Add(new OptionDistributionDto("Çift", mCount, multiPct, false));

            questionDtos.Add(new QuestionAnalysisDto(
                qNo,
                Math.Round(pointVal, 2, MidpointRounding.AwayFromZero),
                correctOpts,
                cCount,
                iCount,
                eCount,
                accuracy,
                optionDtos,
                mCount,
                qDef?.IsCancelled == true,
                qDef?.IsCancelled == true ? null : itemStats[qNo].Difficulty,
                qDef?.IsCancelled == true ? null : itemStats[qNo].Discrimination,
                qDef?.IsCancelled == true ? "İptal" : ItemAnalysis.Quality(itemStats[qNo].Difficulty, itemStats[qNo].Discrimination)));
        }

        var accuracyByQuestionNo = questionDtos.ToDictionary(q => q.QuestionNumber, q => q.AccuracyRate);
        var pointByQuestionNo = questionDtos.ToDictionary(q => q.QuestionNumber, q => q.PointValue);
        var outcomeDtos = learningOutcomes.Select(lo =>
        {
            var mapped = lo.MappedQuestionNumbers
                .Where(qNo => accuracyByQuestionNo.ContainsKey(qNo))
                .ToList();

            // Çıktı başarısı: eşleşen sorularda alınan puanın, bu soruların çıktıya düşen puan payına oranı.
            // Pay = soru puanı × çıktıya ayrılan oran; bir sorunun payları toplamı %100'ü aşmadığı için çift sayım olmaz.
            var shareByQuestion = (lo.QuestionLinks ?? []).ToDictionary(l => l.QuestionNumber, l => l.Share / 100m);
            decimal Weight(int qNo) => pointByQuestionNo[qNo] * shareByQuestion.GetValueOrDefault(qNo, 1m);
            var totalPoints = mapped.Sum(Weight);
            decimal loRate = mapped.Count == 0
                ? 0m
                : totalPoints > 0
                    ? Math.Round(mapped.Sum(qNo => accuracyByQuestionNo[qNo] * Weight(qNo)) / totalPoints, 2, MidpointRounding.AwayFromZero)
                    : Math.Round(mapped.Average(qNo => accuracyByQuestionNo[qNo]), 2, MidpointRounding.AwayFromZero);

            return new LearningOutcomeAnalysisDto(lo.Id, lo.Description, mapped, loRate,
                Math.Round(totalPoints, 2, MidpointRounding.AwayFromZero),
                (lo.QuestionLinks ?? []).Where(l => mapped.Contains(l.QuestionNumber)).ToList(),
                mapped.Count == 0 ? null : loRate >= outcomeThresholdPercent);
        }).ToList();

        StudentExamDetailDto? selectedStudent = null;
        if (selectedStudentId.HasValue)
        {
            selectedStudent = studentDetails.FirstOrDefault(s => s.StudentId == selectedStudentId.Value);
        }
        else if (!string.IsNullOrWhiteSpace(selectedStudentNumber))
        {
            selectedStudent = studentDetails.FirstOrDefault(s =>
                string.Equals(s.StudentNumber, selectedStudentNumber.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        selectedStudent ??= studentDetails.FirstOrDefault();

        return new ExamAnalysisResponse(
            exam.Id,
            exam.OfferingId,
            exam.Offering?.Course?.CourseCode ?? string.Empty,
            exam.Offering?.Course?.CourseName ?? string.Empty,
            exam.Offering?.Term?.AcademicYear ?? string.Empty,
            exam.ExamType,
            exam.MaxScore,
            exam.QuestionCount,
            exam.IsCompleted,
            totalStudents,
            participatedCount,
            averageScore,
            successRate,
            medianScore,
            stdDev,
            minScore,
            maxScoreAchieved,
            histogram,
            questionDtos,
            outcomeDtos,
            selectedStudent,
            studentDetails,
            exam.EvaluationType);
    }

    public static TermEvaluationResponse BuildTermEvaluation(
        CourseOffering offering,
        Exam? midtermExam,
        Exam? finalExam,
        Exam? makeupExam,
        int midtermWeight,
        int finalWeight,
        IReadOnlyList<LetterGradeRange> ranges)
    {
        var midtermByNo = (midtermExam?.Students ?? [])
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var finalByNo = (finalExam?.Students ?? [])
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var makeupByNo = (makeupExam?.Students ?? [])
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var allStudentNumbers = midtermByNo.Keys
            .Union(finalByNo.Keys, StringComparer.OrdinalIgnoreCase)
            .Union(makeupByNo.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(no => no, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var studentEvaluations = new List<TermStudentEvaluationDto>(allStudentNumbers.Count);

        foreach (var studentNo in allStudentNumbers)
        {
            midtermByNo.TryGetValue(studentNo, out var midStudent);
            finalByNo.TryGetValue(studentNo, out var finStudent);
            makeupByNo.TryGetValue(studentNo, out var mkpStudent);

            string fullName = midStudent?.FullName
                ?? finStudent?.FullName
                ?? mkpStudent?.FullName
                ?? string.Empty;

            decimal? midtermScore = midStudent is not null ? (midStudent.FinalExamScore ?? midStudent.RawScore ?? 0m) : null;
            decimal? finalScore = finStudent is not null ? (finStudent.FinalExamScore ?? finStudent.RawScore ?? 0m) : null;
            decimal? makeupScore = mkpStudent is not null ? (mkpStudent.FinalExamScore ?? mkpStudent.RawScore ?? 0m) : null;

            // Bütünleme kuralı: Öğrencinin lehine olacak şekilde EsasFinal = Max(Final, Bütünleme)
            // (-1 / Sınava Girmedi olan notlar ağırlıklı ortalamada 0 olarak değerlendirilir, ortalamadan puan düşürmez)
            decimal midVal = midtermScore is > 0m ? midtermScore.Value : 0m;
            decimal finVal = finalScore is > 0m ? finalScore.Value : 0m;
            decimal mkpVal = makeupScore is > 0m ? makeupScore.Value : 0m;
            decimal effectiveFinal = Math.Max(finVal, mkpVal);
            bool usedMakeup = makeupScore.HasValue && makeupScore.Value >= 0m && mkpVal > finVal;

            decimal termScore = Math.Round(
                midVal * (midtermWeight / 100m) + effectiveFinal * (finalWeight / 100m),
                2,
                MidpointRounding.AwayFromZero);

            termScore = Math.Clamp(termScore, 0m, 100m);

            var letterGrade = ResolveLetterGrade(termScore, ranges);
            var status = letterGrade switch
            {
                "FF" => "Kaldı",
                "DC" => "Şartlı Geçer",
                _ => "Geçti"
            };

            studentEvaluations.Add(new TermStudentEvaluationDto(
                studentNo,
                fullName,
                midtermScore,
                finalScore,
                makeupScore,
                effectiveFinal,
                usedMakeup,
                termScore,
                letterGrade,
                status));
        }

        int total = studentEvaluations.Count;
        decimal classAvg = total > 0
            ? Math.Round(studentEvaluations.Average(s => s.TermScore), 2, MidpointRounding.AwayFromZero)
            : 0m;

        int passed = studentEvaluations.Count(s => s.LetterGrade != "FF");
        decimal passRate = total > 0
            ? Math.Round((decimal)passed * 100m / total, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var dist = ranges.Select(r =>
        {
            int count = studentEvaluations.Count(s => string.Equals(s.LetterGrade, r.Letter, StringComparison.OrdinalIgnoreCase));
            decimal pct = total > 0
                ? Math.Round((decimal)count * 100m / total, 2, MidpointRounding.AwayFromZero)
                : 0m;
            return new LetterGradeDistributionDto(r.Letter, r.Min, r.Max, count, pct);
        }).ToList();

        return new TermEvaluationResponse(
            offering.Id,
            offering.Course.CourseCode,
            offering.Course.CourseName,
            offering.Term.AcademicYear,
            midtermWeight,
            finalWeight,
            finalWeight,
            midtermExam is not null,
            finalExam is not null,
            makeupExam is not null,
            total,
            classAvg,
            passRate,
            dist,
            studentEvaluations);
    }

    public static string ResolveLetterGrade(decimal termScore, IReadOnlyList<LetterGradeRange> ranges)
    {
        int rounded = (int)Math.Clamp(Math.Round(termScore, 0, MidpointRounding.AwayFromZero), 0m, 100m);
        foreach (var range in ranges)
        {
            if (rounded >= range.Min && rounded <= range.Max)
            {
                return range.Letter;
            }
        }

        return "FF";
    }

    public static string NormalizeCorrectOptions(string? options)
    {
        if (string.IsNullOrWhiteSpace(options))
        {
            return string.Empty;
        }

        var parts = options
            .Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim().ToUpperInvariant())
            .Where(p => p is "A" or "B" or "C" or "D" or "E")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return string.Join(',', parts);
    }

    public static bool IsOptionCorrect(string givenOption, string correctOptions)
    {
        if (string.IsNullOrWhiteSpace(givenOption) || string.IsNullOrWhiteSpace(correctOptions))
        {
            return false;
        }

        var given = givenOption.Trim().ToUpperInvariant();
        foreach (var part in correctOptions.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(part.Trim(), given, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string GetAnswerAt(string? rawAnswers, int questionNumber)
    {
        if (string.IsNullOrEmpty(rawAnswers) || questionNumber < 1 || questionNumber > rawAnswers.Length)
        {
            return string.Empty;
        }

        char ch = char.ToUpperInvariant(rawAnswers[questionNumber - 1]);
        return ch is >= 'A' and <= 'E' ? ch.ToString() : string.Empty;
    }

    public static decimal ComputeFinalExamScore(ExamStudent student, decimal maxScore) =>
        student.RawScore == -1m
            ? -1m
            : ClampScore((student.RawScore ?? 0m) + student.ProjectScore + student.BonusScore + student.ManualAdjustment, maxScore);

    public static decimal ClampScore(decimal score, decimal maxScore) =>
        Math.Round(Math.Clamp(score, 0m, maxScore), 2, MidpointRounding.AwayFromZero);

    private static void ApplyScoreMutations(
        ExamStudent student,
        decimal maxScore,
        decimal? rawScore,
        decimal? projectScore,
        decimal? bonusScore,
        decimal? manualAdjustment,
        decimal? finalExamScore)
    {
        if (rawScore.HasValue)
        {
            if (rawScore.Value < 0m)
            {
                student.RawScore = -1m;
                student.FinalExamScore = -1m;
                return;
            }

            student.RawScore = ClampScore(rawScore.Value, maxScore);
        }

        if (projectScore.HasValue)
        {
            student.ProjectScore = Math.Round(Math.Clamp(projectScore.Value, 0m, maxScore), 2, MidpointRounding.AwayFromZero);
        }

        if (bonusScore.HasValue)
        {
            student.BonusScore = Math.Round(bonusScore.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (manualAdjustment.HasValue)
        {
            student.ManualAdjustment = Math.Round(manualAdjustment.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (finalExamScore.HasValue)
        {
            if (finalExamScore.Value < 0m)
            {
                student.RawScore = -1m;
                student.FinalExamScore = -1m;
                return;
            }

            if (student.RawScore == -1m)
            {
                student.RawScore = 0m;
            }

            var clampedTarget = ClampScore(finalExamScore.Value, maxScore);
            var baseComponents = (student.RawScore ?? 0m) + student.ProjectScore + student.BonusScore;
            student.ManualAdjustment = Math.Round(clampedTarget - baseComponents, 2, MidpointRounding.AwayFromZero);
            student.FinalExamScore = clampedTarget;
        }
        else
        {
            student.FinalExamScore = ComputeFinalExamScore(student, maxScore);
        }
    }

    private static ScoresOverviewResponse BuildScoresOverview(
        Exam exam,
        IReadOnlyList<ExamStudent> students,
        IReadOnlyList<OpticalRecord> opticals)
    {
        var opticalByStudentId = opticals
            .Where(OpticalMarks.IsScoringMatch)
            .GroupBy(r => r.MatchedExamStudentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var dtos = students.Select(s =>
        {
            opticalByStudentId.TryGetValue(s.Id, out var rec);
            return ToStudentDto(s, rec);
        }).ToList();

        var validScores = dtos
            .Select(s => s.FinalExamScore ?? s.RawScore ?? 0m)
            .Where(score => score >= 0m)
            .ToList();

        decimal avg = validScores.Count > 0
            ? Math.Round(validScores.Average(), 2, MidpointRounding.AwayFromZero)
            : 0m;

        return new ScoresOverviewResponse(exam.Id, exam.MaxScore, exam.CurrentStep, dtos.Count, avg, dtos);
    }

    private static ExamStudentDto ToStudentDto(ExamStudent s, OpticalRecord? matchedRecord) => new(
        s.Id,
        s.StudentNumber,
        s.FullName,
        s.RawScore,
        s.ProjectScore,
        s.BonusScore,
        s.ManualAdjustment,
        s.FinalExamScore,
        matchedRecord?.BookletType,
        matchedRecord?.MatchType ?? MatchType.Unmatched);

    private static OpticalPreviewItemDto ToOpticalPreviewDto(OpticalRecord r, int lineNumber, ExamStudent? matched) => new(
        r.Id,
        lineNumber,
        r.RawLine,
        r.ParsedStudentNumber,
        r.ParsedName,
        r.ParsedExamType,
        r.BookletType,
        r.RawAnswers,
        r.MatchedExamStudentId,
        matched?.StudentNumber,
        matched?.FullName,
        r.MatchType,
        OpticalMarks.IsAnswerKeyRow(r));

    private static IReadOnlyList<int> DeserializeQuestionNumbers(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<int>>(json, JsonOptions) ?? [];

    private static string FormatExamTypeTurkish(ExamType type) => type switch
    {
        ExamType.Midterm => "Vize",
        ExamType.Final => "Final",
        ExamType.Makeup => "Bütünleme",
        _ => type.ToString()
    };

    /// <summary>
    /// Excel formunun sol üst köşesi için resmi Selçuk Üniversitesi amblemini (PNG) döner.
    /// </summary>
    private static byte[] CreateSelcukLogoPngBytes() => SelcukLogoData.PngBytes;
}
