using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Reports;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Rapor iş akışı (hoca geri bildirimi madde 10, 11): genel değerlendirme, örnek kağıt sayıları, yapay zekâ taslağı,
/// "Bölüm Başkanlığına Gönder" ve revizyon isteme. Taslak düzenleme dersin öğretim elemanlarına (sorumlu + yardımcı), göndermek sorumluya,
/// revizyon isteme bölüm başkanlığına/dekanlığa aittir; yetki ScopeAuthorizationFilter ile API düzeyinde uygulanır.
/// </summary>
[ApiController]
public sealed class CourseReportsController(ICourseReportService reports) : ApiControllerBase
{
    private OfferingContext? Scope => HttpContext?.Items[ScopeAuthorizationFilter.ContextItemKey] as OfferingContext;

    [HttpGet("api/offerings/{offeringId:int}/reports")]
    public async Task<ActionResult<IReadOnlyList<CourseReportDto>>> ListForOffering(int offeringId, CancellationToken ct) =>
        Ok(await reports.ListForOfferingAsync(offeringId, ct));

    [HttpGet("api/report-submissions")]
    public async Task<ActionResult<IReadOnlyList<SubmittedReportListItemDto>>> Submitted([FromQuery] int? termId, CancellationToken ct) =>
        Ok(await reports.ListSubmittedAsync(termId, ct));

    // ---- Sınav raporu ----

    [HttpGet("api/exams/{examId:int}/report")]
    public async Task<ActionResult<CourseReportDto>> GetExam(int examId, CancellationToken ct) =>
        FromResult(await reports.GetAsync(Scope!.OfferingId, examId, ct));

    [HttpPut("api/exams/{examId:int}/report")]
    public async Task<ActionResult<CourseReportDto>> UpdateExam(int examId, [FromBody] UpdateCourseReportRequest request, CancellationToken ct) =>
        FromResult(await reports.UpdateAsync(Scope!.OfferingId, examId, request, ct));

    [HttpPost("api/exams/{examId:int}/report/ai-draft")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("AiGeneralEvaluationDrafted")]
    public async Task<ActionResult<CourseReportDto>> AiDraft(int examId, CancellationToken ct)
    {
        try
        {
            return FromResult(await reports.GenerateAiDraftAsync(examId, ct));
        }
        catch (AiNotConfiguredException ex)
        {
            return Failure(ServiceErrorType.Validation, ex.Message + " Genel değerlendirmeyi kendiniz yazabilirsiniz.", ErrorCodes.AiNotConfigured);
        }
        catch (AiUpstreamException ex)
        {
            return Failure(ServiceErrorType.Validation, ex.Message + " Genel değerlendirmeyi kendiniz yazabilirsiniz.", ex.Code);
        }
    }

    [HttpPost("api/exams/{examId:int}/report/submit")]
    [ScopePermission(Permission.SubmitReport)]
    public async Task<ActionResult<CourseReportDto>> SubmitExam(int examId, [FromBody] SubmitCourseReportRequest? request, CancellationToken ct) =>
        FromResult(await reports.SubmitAsync(Scope!.OfferingId, examId, request ?? new SubmitCourseReportRequest(), ct));

    [HttpPost("api/exams/{examId:int}/report/request-revision")]
    [ScopePermission(Permission.ReviewReports)]
    public async Task<ActionResult<CourseReportDto>> RevisionExam(int examId, [FromBody] RequestRevisionRequest request, CancellationToken ct) =>
        FromResult(await reports.RequestRevisionAsync(Scope!.OfferingId, examId, request, ct));

    // ---- Dönem sonu raporu ----

    [HttpGet("api/offerings/{offeringId:int}/term-report")]
    public async Task<ActionResult<CourseReportDto>> GetTerm(int offeringId, CancellationToken ct) =>
        FromResult(await reports.GetAsync(offeringId, null, ct));

    [HttpPut("api/offerings/{offeringId:int}/term-report")]
    public async Task<ActionResult<CourseReportDto>> UpdateTerm(int offeringId, [FromBody] UpdateCourseReportRequest request, CancellationToken ct) =>
        FromResult(await reports.UpdateAsync(offeringId, null, request, ct));

    [HttpPost("api/offerings/{offeringId:int}/term-report/submit")]
    [ScopePermission(Permission.SubmitReport)]
    public async Task<ActionResult<CourseReportDto>> SubmitTerm(int offeringId, [FromBody] SubmitCourseReportRequest? request, CancellationToken ct) =>
        FromResult(await reports.SubmitAsync(offeringId, null, request ?? new SubmitCourseReportRequest(), ct));

    [HttpPost("api/offerings/{offeringId:int}/term-report/request-revision")]
    [ScopePermission(Permission.ReviewReports)]
    public async Task<ActionResult<CourseReportDto>> RevisionTerm(int offeringId, [FromBody] RequestRevisionRequest request, CancellationToken ct) =>
        FromResult(await reports.RequestRevisionAsync(offeringId, null, request, ct));
}
