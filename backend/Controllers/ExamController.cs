using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

[RequiresSubmittedReport]
[Route("api/exams")]
public sealed class ExamController(
    AppDbContext db,
    IScoringService scoringService,
    IMatchingService matchingService,
    IAuditLogger audit,
    ILogger<ExamController> logger,
    SelcukSDS.Api.Services.Booklets.IBookletMappingService? bookletMapping = null) : ApiControllerBase
{
    /// <summary>Sınav özet bilgisini döner.</summary>
    [HttpGet("{examId:int}")]
    public async Task<ActionResult<ExamSummaryDto>> Get(int examId, CancellationToken ct)
    {
        var dto = await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == examId)).FirstAsync(ct);
        return Ok(dto);
    }

    /// <summary>Sınavın değerlendirme türünü (Çoktan Seçmeli / Açık Uçlu) değiştirir.</summary>
    [HttpPut("{examId:int}/evaluation-type")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamEvaluationTypeChanged")]
    public async Task<ActionResult<ExamSummaryDto>> UpdateEvaluationType(
        int examId,
        [FromBody] UpdateEvaluationTypeRequest request,
        CancellationToken ct)
    {
        var exam = await db.Exams
            .Include(e => e.Students)
            .FirstAsync(e => e.Id == examId, ct);

        exam.EvaluationType = request.EvaluationType;
        if (request.EvaluationType == EvaluationType.OpenEnded && exam.Students.Count > 0 && exam.CurrentStep < 4)
        {
            exam.CurrentStep = 4;
        }

        await db.SaveChangesAsync(ct);

        var dto = await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == examId)).FirstAsync(ct);
        return Ok(dto);
    }

    [HttpDelete("{examId:int}")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamDeleted")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int examId, CancellationToken ct)
    {
        var exam = await db.Exams.FirstAsync(e => e.Id == examId, ct);
        db.Exams.Remove(exam);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Sınav {ExamId} silindi.", examId);
        return NoContent();
    }

    // ==================== ADIM 1: DOSYA YÜKLEME VE AYRIŞTIRMA ====================

    /// <summary>
    /// Adım 1: Sınıf listesi (.xlsx) ve/veya optik okuyucu (.txt) dosyalarını yükler ve ayrıştırır.
    /// </summary>
    [HttpPost("{examId:int}/upload-files")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamFilesUploaded")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<UploadFilesResponse>> UploadFiles(
        int examId,
        IFormFile? classListFile,
        IFormFile? opticalFile,
        CancellationToken ct)
    {
        // Esnek form alanı adlarını da destekle (.xlsx ve .txt uzantısına göre otomatik algıla)
        if (classListFile is null || opticalFile is null)
        {
            foreach (var f in Request.Form.Files)
            {
                var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
                if (classListFile is null && ext is ".xlsx" or ".xls")
                {
                    classListFile = f;
                }
                else if (opticalFile is null && ext is ".txt" or ".dat" or ".opt")
                {
                    opticalFile = f;
                }
            }
        }

        await using var classStream = classListFile?.OpenReadStream();
        await using var opticalStream = opticalFile?.OpenReadStream();

        return FromResult(await scoringService.UploadFilesAsync(examId, classStream, opticalStream, ct));
    }

    // ==================== ADIM 2: CEVAP ANAHTARI VE OPTİK ÖNİZLEME ====================

    /// <summary>
    /// Adım 2 ("Optikten Seç"): Optik dosyadaki ayrıştırılmış satırları listeler.
    /// </summary>
    [HttpGet("{examId:int}/optical-preview")]
    public async Task<ActionResult<IReadOnlyList<OpticalPreviewItemDto>>> GetOpticalPreview(int examId, CancellationToken ct)
    {
        return FromResult(await scoringService.GetOpticalPreviewAsync(examId, ct));
    }

    [HttpGet("{examId:int}/answer-key")]
    public async Task<ActionResult<AnswerKeyResponse>> GetAnswerKey(int examId, CancellationToken ct)
    {
        return FromResult(await scoringService.GetAnswerKeyAsync(examId, ct));
    }

    /// <summary>
    /// Adım 2: Cevap anahtarını, dinamik puan dağılımını ve çoklu doğru şık ayarlarını kaydeder.
    /// </summary>
    [HttpPost("{examId:int}/answer-key")]
    public async Task<ActionResult<AnswerKeyResponse>> SaveAnswerKey(
        int examId, [FromBody] SaveAnswerKeyRequest request, CancellationToken ct)
    {
        return FromResult(await scoringService.SaveAnswerKeyAsync(examId, request, ct));
    }

    /// <summary>Kitapçıklar arası soru/seçenek eşleştirmesi (A kitapçığı esas alınır).</summary>
    [HttpGet("{examId:int}/booklet-mapping")]
    public async Task<ActionResult<BookletMappingResponse>> GetBookletMapping(int examId, CancellationToken ct) =>
        FromResult(await bookletMapping!.GetAsync(examId, ct));

    /// <summary>Eşleştirmeyi kaydeder; Confirm=true öğretim elemanının son onayıdır.</summary>
    [HttpPut("{examId:int}/booklet-mapping")]
    public async Task<ActionResult<BookletMappingResponse>> SaveBookletMapping(
        int examId, [FromBody] SaveBookletMappingRequest request, CancellationToken ct) =>
        FromResult(await bookletMapping!.SaveAsync(examId, request, ct));

    public const string AnswerKeyNotApprovedMessage =
        "Cevap anahtarı henüz onaylanmadı. Cevap Anahtarı adımında anahtarı kontrol edip onaylamadan değerlendirme başlatılamaz.";

    public const string BookletMappingNotConfirmedMessage =
        "Birden fazla kitapçık var ve kitapçıklar arası soru/seçenek eşleştirmesi onaylanmadı. Cevap Anahtarı adımındaki " +
        "Kitapçık Eşleştirme bölümünü kontrol edip onaylayın.";

    /// <summary>Onaysız cevap anahtarı veya onaysız kitapçık eşleştirmesiyle değerlendirme başlatılmaz.</summary>
    private async Task<ActionResult?> EvaluationGateAsync(int examId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking()
            .Select(e => new { e.Id, e.EvaluationType, e.BookletCount, e.AnswerKeyApprovedAt, e.BookletMappingConfirmedAt })
            .FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null || exam.EvaluationType != EvaluationType.MultipleChoice)
        {
            return null;
        }

        if (exam.AnswerKeyApprovedAt is null)
        {
            return Failure(ServiceErrorType.Validation, AnswerKeyNotApprovedMessage, "ANSWER_KEY_NOT_APPROVED");
        }

        return exam.BookletCount > 1 && exam.BookletMappingConfirmedAt is null
            ? Failure(ServiceErrorType.Validation, BookletMappingNotConfirmedMessage, "BOOKLET_MAPPING_NOT_CONFIRMED")
            : null;
    }

    // ==================== ADIM 3: VERİ EŞLEŞTİRME (EXACT / FUZZY / MANUAL) ====================

    [HttpGet("{examId:int}/match")]
    public async Task<ActionResult<MatchingSummaryResponse>> GetMatching(int examId, CancellationToken ct)
    {
        return FromResult(await matchingService.GetMatchingSummaryAsync(examId, ct));
    }

    /// <summary>
    /// Adım 3: Sınıf listesi ile optik kayıtları Exact + Fuzzy algoritmasıyla eşleştirir ve puanları günceller.
    /// </summary>
    [HttpPost("{examId:int}/match")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamMatchingRun")]
    public async Task<ActionResult<MatchingSummaryResponse>> RunMatch(int examId, CancellationToken ct)
    {
        var matchResult = await matchingService.RunAutomaticMatchAsync(examId, preserveManualMatches: false, ct);
        if (!matchResult.IsSuccess)
        {
            return Failure(matchResult.ErrorType!.Value, matchResult.Error!);
        }

        // Cevap anahtarı varsa puanları da yeniden hesapla
        if (await db.ExamQuestions.AnyAsync(q => q.ExamId == examId, ct))
        {
            await scoringService.CalculateScoresAsync(examId, ct);
            matchResult = await matchingService.GetMatchingSummaryAsync(examId, ct);
        }

        return FromResult(matchResult);
    }

    /// <summary>
    /// Adım 3: Eşleşmeyen kayıtları manuel eşleştirir veya ResetAll=true ise varsayılan eşleştirmeye sıfırlar.
    /// </summary>
    [HttpPut("{examId:int}/manual-match")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamManualMatch")]
    public async Task<ActionResult<MatchingSummaryResponse>> ManualMatch(
        int examId, [FromBody] ManualMatchRequest request, CancellationToken ct)
    {
        var result = await matchingService.ApplyManualMatchAsync(examId, request, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!);
        }

        if (await db.ExamQuestions.AnyAsync(q => q.ExamId == examId, ct))
        {
            await scoringService.CalculateScoresAsync(examId, ct);
            result = await matchingService.GetMatchingSummaryAsync(examId, ct);
        }

        return FromResult(result);
    }

    /// <summary>
    /// Adım 3: Şüpheli (esnek) eşleşme önerilerini onaylar veya reddeder. Onaylanmayan öneriler puanlamaya girmez.
    /// </summary>
    [HttpPost("{examId:int}/match/confirm")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamMatchConfirmed")]
    public async Task<ActionResult<MatchingSummaryResponse>> ConfirmMatches(
        int examId, [FromBody] ConfirmMatchesRequest request, CancellationToken ct)
    {
        var result = await matchingService.ConfirmMatchesAsync(examId, request, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!);
        }

        if (await db.ExamQuestions.AnyAsync(q => q.ExamId == examId, ct))
        {
            await scoringService.CalculateScoresAsync(examId, ct);
            result = await matchingService.GetMatchingSummaryAsync(examId, ct);
        }

        return FromResult(result);
    }

    /// <summary>Tüm manuel eşleştirmeleri sıfırlayarak varsayılan otomatik eşleştirmeye döner.</summary>
    [HttpPost("{examId:int}/reset-matches")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamMatchesReset")]
    public Task<ActionResult<MatchingSummaryResponse>> ResetMatches(int examId, CancellationToken ct) =>
        ManualMatch(examId, new ManualMatchRequest { ResetAll = true }, ct);

    /// <summary>
    /// Adım 3: Herhangi bir optik kayıtla eşleşmeyen sınıf listesi öğrencilerini sınava girmedi (-1) olarak işaretler.
    /// </summary>
    [HttpPost("{examId:int}/mark-unmatched-absent")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamUnmatchedMarkedAbsent")]
    public async Task<ActionResult<MatchingSummaryResponse>> MarkUnmatchedAbsent(int examId, CancellationToken ct)
    {
        var result = await matchingService.MarkUnmatchedStudentsAbsentAsync(examId, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!);
        }

        if (await db.ExamQuestions.AnyAsync(q => q.ExamId == examId, ct))
        {
            await scoringService.CalculateScoresAsync(examId, ct);
            result = await matchingService.GetMatchingSummaryAsync(examId, ct);
        }

        return FromResult(result);
    }

    // ==================== ADIM 4: PUANLAMA, PROJE VE BONUS ====================

    [HttpGet("{examId:int}/scores")]
    public async Task<ActionResult<ScoresOverviewResponse>> GetScores(int examId, CancellationToken ct)
    {
        return FromResult(await scoringService.GetScoresAsync(examId, ct));
    }

    [HttpPost("{examId:int}/calculate-scores")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("ExamScoresCalculated")]
    public async Task<ActionResult<ScoresOverviewResponse>> CalculateScores(int examId, CancellationToken ct)
    {
        if (await db.OpticalRecords.AnyAsync(r => r.ExamId == examId && r.MatchType == MatchType.FuzzyPending, ct))
        {
            return Failure(ServiceErrorType.Validation, ScoringService.PendingMatchesMessage);
        }

        if (await EvaluationGateAsync(examId, ct) is { } gate)
        {
            return gate;
        }

        return FromResult(await scoringService.CalculateScoresAsync(examId, ct));
    }

    /// <summary>
    /// Proje, ödev, kısa sınav ve bonus artık sınav puanına eklenmez; değerlendirme planında ilgili sınav grubunun
    /// (Vize/Final) içinde grup içi ağırlıkla veya ayrı bonus bileşeni olarak tanımlanır. Bu uç noktalar geriye dönük
    /// uyumluluk için durur ve açıklayıcı bir hata döndürür.
    /// </summary>
    public const string ComponentsMovedMessage =
        "Proje, ödev, kısa sınav ve bonus puanları sınav puanına eklenmez. Bunları dersin Değerlendirme Planı'nda " +
        "ilgili sınav grubuna (Vize/Final) grup içi ağırlıkla veya ayrı bir Bonus bileşeni olarak tanımlayıp girin.";

    [HttpPost("{examId:int}/project-scores")]
    public ActionResult UploadProjectScores(int examId) =>
        Failure(ServiceErrorType.Validation, ComponentsMovedMessage, "COMPONENTS_MOVED_TO_PLAN");

    [HttpPost("{examId:int}/bonus")]
    public ActionResult ApplyBonus(int examId) =>
        Failure(ServiceErrorType.Validation, ComponentsMovedMessage, "COMPONENTS_MOVED_TO_PLAN");

    /// <summary>Adım 4: Tek bir öğrencinin düzeltilmiş sınav puanını günceller. Kapalı dönemde yalnızca sorumlu, gerekçeyle.</summary>
    [HttpPut("{examId:int}/students/{studentId:int}/score")]
    [AllowClosedTermCorrection]
    public async Task<ActionResult<ExamStudentDto>> UpdateStudentScore(
        int examId, int studentId, [FromBody] UpdateStudentScoreRequest request, CancellationToken ct)
    {
        if (ReasonError(request.Reason) is { } reasonError)
        {
            return reasonError;
        }

        if (request.ProjectScore is not null and not 0m || request.BonusScore is not null and not 0m)
        {
            return Failure(ServiceErrorType.Validation, ComponentsMovedMessage, "COMPONENTS_MOVED_TO_PLAN");
        }

        RecordClosedTermCorrection(examId, new
        {
            studentId, request.RawScore, request.ProjectScore, request.BonusScore, request.ManualAdjustment, request.FinalExamScore
        }, request.Reason);
        return FromResult(await scoringService.UpdateStudentScoreAsync(examId, studentId, request, ct));
    }

    /// <summary>Adım 4: Birden fazla öğrencinin puanlarını topluca günceller. Kapalı dönemde yalnızca sorumlu, gerekçeyle.</summary>
    [HttpPut("{examId:int}/scores")]
    [AllowClosedTermCorrection]
    public async Task<ActionResult<ScoresOverviewResponse>> BatchUpdateScores(
        int examId, [FromBody] BatchUpdateStudentScoresRequest request, CancellationToken ct)
    {
        if (ReasonError(request.Reason) is { } reasonError)
        {
            return reasonError;
        }

        if (request.Items.Any(i => i.ProjectScore is not null and not 0m || i.BonusScore is not null and not 0m))
        {
            return Failure(ServiceErrorType.Validation, ComponentsMovedMessage, "COMPONENTS_MOVED_TO_PLAN");
        }

        RecordClosedTermCorrection(examId, new { request.Items }, request.Reason);
        return FromResult(await scoringService.BatchUpdateStudentScoresAsync(examId, request, ct));
    }

    private OfferingContext? ScopeContext =>
        HttpContext?.Items[ScopeAuthorizationFilter.ContextItemKey] as OfferingContext;

    /// <summary>Every score change needs a reason (yönerge §3 "Not düzenleme"), not only in closed terms.</summary>
    private ActionResult? ReasonError(string? reason) =>
        string.IsNullOrWhiteSpace(reason)
            ? Failure(ServiceErrorType.Validation, ScoringService.ReasonRequiredMessage, ErrorCodes.ReasonRequired)
            : null;

    /// <summary>Audit row is added before the service call so the service's SaveChanges persists both together.</summary>
    private void RecordClosedTermCorrection(int examId, object payload, string? reason)
    {
        if (ScopeContext is { TermStatus: TermStatus.Closed } scope)
        {
            audit.Record(AuditActions.ScoreCorrectedInClosedTerm, nameof(Exam), examId,
                newValues: payload, reason: reason, departmentId: scope.DepartmentId);
        }
    }

    /// <summary>Not değişiklik geçmişi (kim, ne zaman, eski → yeni, gerekçe). studentId verilirse yalnızca o öğrenci.</summary>
    [HttpGet("{examId:int}/score-changes")]
    public async Task<ActionResult<IReadOnlyList<ScoreChangeDto>>> GetScoreChanges(
        int examId, [FromQuery] int? studentId, CancellationToken ct)
    {
        return FromResult(await scoringService.GetScoreChangesAsync(examId, studentId, ct));
    }

    /// <summary>Öğrencinin son not değişikliğini gerekçeyle geri alır (geri alma da kaydedilir).</summary>
    [HttpPost("{examId:int}/students/{studentId:int}/score-changes/revert")]
    [AllowClosedTermCorrection]
    public async Task<ActionResult<ExamStudentDto>> RevertLastScoreChange(
        int examId, int studentId, [FromBody] RevertScoreChangeRequest request, CancellationToken ct)
    {
        if (ReasonError(request.Reason) is { } reasonError)
        {
            return reasonError;
        }

        RecordClosedTermCorrection(examId, new { studentId, revert = true }, request.Reason);
        return FromResult(await scoringService.RevertLastScoreChangeAsync(examId, studentId, request.Reason, ct));
    }

    // ==================== ADIM 5: ÖĞRENME ÇIKTILARI VE TAMAMLAMA ====================

    [HttpGet("{examId:int}/learning-outcomes")]
    public async Task<ActionResult<IReadOnlyList<LearningOutcomeDto>>> GetLearningOutcomes(int examId, CancellationToken ct)
    {
        return FromResult(await scoringService.GetLearningOutcomesAsync(examId, ct));
    }

    /// <summary>
    /// Adım 5: Öğrenme çıktılarını ve soru eşlemelerini kaydedip sınavı tamamlar (IsCompleted = true).
    /// </summary>
    [HttpPost("{examId:int}/complete")]
    public async Task<ActionResult<ExamSummaryDto>> CompleteExam(
        int examId, [FromBody] CompleteExamRequest? request, CancellationToken ct)
    {
        if (await EvaluationGateAsync(examId, ct) is { } gate)
        {
            return gate;
        }

        var result = await scoringService.CompleteExamAsync(examId, request ?? new CompleteExamRequest(), ct);
        if (result.IsSuccess)
        {
            var dept = await db.Exams.Where(e => e.Id == examId).Select(e => e.Offering.Course.DepartmentId).FirstAsync(ct);
            audit.Record(AuditActions.ExamCompleted, nameof(Exam), examId, departmentId: dept);
            await db.SaveChangesAsync(ct);
        }

        return FromResult(result);
    }

    // ==================== SINAV ANALİZ RAPORU VE EXCEL ÇIKTISI ====================

    /// <summary>
    /// Sınav istatistikleri, histogram (0-10..90-100), soru/şık analizi ve öğrenci detay raporunu döner.
    /// </summary>
    [HttpGet("{examId:int}/analysis")]
    public async Task<ActionResult<ExamAnalysisResponse>> GetAnalysis(
        int examId,
        [FromQuery] int? studentId,
        [FromQuery] string? studentNumber,
        CancellationToken ct)
    {
        return FromResult(await scoringService.GetExamAnalysisAsync(examId, studentId, studentNumber, ct));
    }

    /// <summary>Sınav analiz raporunu ClosedXML ile Excel (.xlsx) olarak indirir.</summary>
    [HttpGet("{examId:int}/export-excel")]
    public async Task<IActionResult> ExportExcel(int examId, CancellationToken ct)
    {
        var result = await scoringService.ExportExamAnalysisExcelAsync(examId, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!);
        }

        var (content, fileName) = result.Value;
        return File(
            content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }
}
