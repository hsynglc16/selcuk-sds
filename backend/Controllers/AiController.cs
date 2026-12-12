using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Ai;

using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// AI-assisted features of an exam (yönerge §3, §4). Every route carries {examId}, so the global
/// ScopeAuthorizationFilter applies: GET → ViewOffering, other methods → EditExam (same as saving the answer key).
/// AI output is always a draft; nothing here changes scores.
/// </summary>
[RequiresSubmittedReport]
[Route("api/exams/{examId:int}/ai")]
public sealed class AiController(
    IAiAnswerKeyService answerKeys,
    IAiOutcomeMappingService outcomeMapping,
    IAiImprovementService improvements) : ApiControllerBase
{
    /// <summary>Parses a PDF/DOCX question file into a draft answer key (not saved).</summary>
    [HttpPost("parse-question-file")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("AiQuestionFileParsed")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(AiAnswerKeyService.MaxFileBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = AiAnswerKeyService.MaxFileBytes + 1024 * 1024)]
    public Task<ActionResult<ParseQuestionFileResponse>> ParseQuestionFile(int examId, IFormFile? file, CancellationToken ct) =>
        RunAsync(async () =>
        {
            file ??= Request.Form.Files.FirstOrDefault();
            if (file is null)
            {
                return Failure(ServiceErrorType.Validation, "Soru dosyası (PDF veya .docx) seçilmedi.");
            }

            await using var stream = file.OpenReadStream();
            return FromResult(await answerKeys.ParseQuestionFileAsync(examId, file.FileName, stream, file.Length, ct));
        });

    /// <summary>Suggests question → learning outcome links for the exam's pinned outcome set (not saved).</summary>
    [HttpPost("suggest-outcome-mapping")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("AiOutcomeMappingSuggested")]
    public Task<ActionResult<SuggestOutcomeMappingResponse>> SuggestOutcomeMapping(
        int examId, [FromBody] SuggestOutcomeMappingRequest request, CancellationToken ct) =>
        RunAsync(async () => FromResult(await outcomeMapping.SuggestAsync(examId, request, ct)));

    /// <summary>Generates improvement suggestions from the computed analysis; inconsistent ones are dropped.</summary>
    [HttpPost("improvement-suggestions")]
    [SelcukSDS.Api.Services.Audit.AuditOperation("AiImprovementSuggestionsGenerated")]
    public Task<ActionResult<GenerateImprovementSuggestionsResponse>> GenerateImprovementSuggestions(int examId, CancellationToken ct) =>
        RunAsync(async () => FromResult(await improvements.GenerateAsync(examId, ct)));

    [HttpGet("improvement-suggestions")]
    public async Task<ActionResult<IReadOnlyList<ImprovementSuggestionDto>>> ListImprovementSuggestions(int examId, CancellationToken ct) =>
        FromResult(await improvements.ListAsync(examId, ct));

    [HttpPost("improvement-suggestions/{suggestionId:int}/accept")]
    public async Task<ActionResult<ImprovementSuggestionDto>> AcceptImprovementSuggestion(
        int examId, int suggestionId, [FromBody] ReviewImprovementSuggestionRequest? request, CancellationToken ct) =>
        FromResult(await improvements.AcceptAsync(examId, suggestionId, request?.InstructorNote, ct));

    [HttpPut("improvement-suggestions/{suggestionId:int}")]
    public async Task<ActionResult<ImprovementSuggestionDto>> EditImprovementSuggestion(
        int examId, int suggestionId, [FromBody] EditImprovementSuggestionRequest request, CancellationToken ct) =>
        FromResult(await improvements.EditAsync(examId, suggestionId, request, ct));

    [HttpPost("improvement-suggestions/{suggestionId:int}/reject")]
    public async Task<ActionResult<ImprovementSuggestionDto>> RejectImprovementSuggestion(
        int examId, int suggestionId, [FromBody] ReviewImprovementSuggestionRequest? request, CancellationToken ct) =>
        FromResult(await improvements.RejectAsync(examId, suggestionId, request?.InstructorNote, ct));

    /// <summary>The instructor's own evaluation, stored next to the AI suggestions.</summary>
    [HttpPost("improvement-suggestions/manual")]
    public async Task<ActionResult<ImprovementSuggestionDto>> AddInstructorEvaluation(
        int examId, [FromBody] AddInstructorEvaluationRequest request, CancellationToken ct) =>
        FromResult(await improvements.AddInstructorEvaluationAsync(examId, request, ct));

    private async Task<ActionResult<T>> RunAsync<T>(Func<Task<ActionResult<T>>> action)
    {
        try
        {
            return await action();
        }
        catch (AiNotConfiguredException ex)
        {
            return AiProblem(StatusCodes.Status503ServiceUnavailable, "Yapay zekâ kullanılamıyor", ex.Message, ErrorCodes.AiNotConfigured);
        }
        catch (AiUpstreamException ex)
        {
            return AiProblem(StatusCodes.Status502BadGateway, "Yapay zekâ servisi hatası", ex.Message, ex.Code);
        }
    }

    private ObjectResult AiProblem(int status, string title, string detail, string code)
    {
        var result = Problem(detail: detail, statusCode: status, title: title);
        if (result.Value is ProblemDetails problem)
        {
            problem.Extensions["code"] = code;
        }
        return result;
    }
}

/// <summary>AI invocation log for faculty management (Dekanlık): model, version, time, user, outcome.</summary>
[Route("api/ai/invocations")]
[Authorize(Policy = Policies.FacultyManagement)]
public sealed class AiInvocationsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<AiInvocationDto>>> List(
        [FromQuery] string? feature,
        [FromQuery] bool? succeeded,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = db.AiInvocations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(feature)) query = query.Where(a => a.Feature == feature);
        if (succeeded is not null) query = query.Where(a => a.Succeeded == succeeded);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AiInvocationDto(
                a.Id, a.OccurredAt, a.UserId,
                db.Users.Where(u => u.Id == a.UserId).Select(u => u.FullName).FirstOrDefault(),
                a.ExamId, a.Feature, a.Model, a.ModelVersion, a.PromptSummary, a.InputSummary,
                a.Succeeded, a.ErrorMessage, a.DurationMs))
            .ToListAsync(ct);

        return Ok(new PagedResult<AiInvocationDto>(items, page, pageSize, total));
    }
}
