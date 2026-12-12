using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Assessment;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Assessment plan (weights, makeup replacing final, project/homework/quiz components) and
/// plan-based term evaluation. {offeringId} routes are guarded by ScopeAuthorizationFilter.
/// </summary>
[Route("api/offerings/{offeringId:int}")]
public sealed class AssessmentPlanController(
    IAssessmentPlanService plans,
    ITermEvaluationService termEvaluation,
    IFileParsingService fileParser) : ApiControllerBase
{
    [HttpGet("assessment-plan")]
    public async Task<ActionResult<AssessmentPlanDto>> GetPlan(int offeringId, CancellationToken ct) =>
        Ok(await plans.GetPlanAsync(offeringId, ct));

    [HttpPut("assessment-plan")]
    [ScopePermission(Permission.EditAssessmentPlan)]
    public async Task<ActionResult<AssessmentPlanDto>> SavePlan(int offeringId, [FromBody] SaveAssessmentPlanRequest request, CancellationToken ct) =>
        FromResult(await plans.UpdatePlanAsync(offeringId, request, ct));

    [HttpGet("assessment-components/{componentId:int}/scores")]
    [RequiresSubmittedReport(termReport: true)]
    public async Task<ActionResult<DirectScoresDto>> GetScores(int offeringId, int componentId, CancellationToken ct) =>
        FromResult(await plans.GetDirectScoresAsync(offeringId, componentId, ct));

    [HttpPut("assessment-components/{componentId:int}/scores")]
    public async Task<ActionResult<DirectScoresDto>> SaveScores(
        int offeringId, int componentId, [FromBody] SaveDirectScoresRequest request, CancellationToken ct) =>
        FromResult(await plans.SaveDirectScoresAsync(offeringId, componentId, request, ct));

    /// <summary>Excel with "Öğrenci No" and a score column (same format as the former project-score upload).</summary>
    [HttpPost("assessment-components/{componentId:int}/scores/upload")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<DirectScoresDto>> UploadScores(int offeringId, int componentId, IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ParsedProjectScore> parsed;
        try
        {
            await using var stream = file.OpenReadStream();
            parsed = fileParser.ParseProjectScoresExcel(stream);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or InvalidOperationException)
        {
            return Failure(ServiceErrorType.Validation, "Excel dosyası okunamadı: " + ex.Message);
        }

        var rows = parsed
            .GroupBy(p => p.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SaveDirectScoreRow(g.Key, null, Math.Clamp(g.Last().ProjectScore, 0m, 100m)))
            .ToList();
        return FromResult(await plans.SaveDirectScoresAsync(offeringId, componentId, new SaveDirectScoresRequest(rows, "Excel yükleme"), ct));
    }

    [HttpGet("plan-term-evaluation")]
    [RequiresSubmittedReport(termReport: true)]
    public async Task<ActionResult<PlanTermEvaluationResponse>> Evaluate(int offeringId, CancellationToken ct) =>
        FromResult(await termEvaluation.EvaluateAsync(offeringId, ct));

    [HttpGet("plan-term-evaluation/export-excel")]
    [RequiresSubmittedReport(termReport: true)]
    public async Task<IActionResult> Export(int offeringId, CancellationToken ct)
    {
        var result = await termEvaluation.ExportExcelAsync(offeringId, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var (content, fileName) = result.Value;
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
}
