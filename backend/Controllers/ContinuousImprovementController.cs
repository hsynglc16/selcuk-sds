using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Improvement;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// MÜDEK improvement actions and the course question bank. {offeringId} routes are guarded by
/// ScopeAuthorizationFilter: reads need ViewOffering, writes need EditExam (course staff in a writable term).
/// </summary>
[Route("api/offerings/{offeringId:int}")]
public sealed class ContinuousImprovementController(IContinuousImprovementService service) : ApiControllerBase
{
    [HttpGet("improvement-actions")]
    public async Task<ActionResult<ImprovementActionsResponse>> GetActions(int offeringId, CancellationToken ct) =>
        FromResult(await service.GetActionsAsync(offeringId, ct));

    [HttpPost("improvement-actions")]
    public async Task<ActionResult<ImprovementActionDto>> CreateAction(
        int offeringId, [FromBody] CreateImprovementActionRequest request, CancellationToken ct) =>
        FromResult(await service.CreateActionAsync(offeringId, request, ct));

    [HttpPut("improvement-actions/{actionId:int}")]
    public async Task<ActionResult<ImprovementActionDto>> UpdateAction(
        int offeringId, int actionId, [FromBody] UpdateImprovementActionRequest request, CancellationToken ct) =>
        FromResult(await service.UpdateActionAsync(offeringId, actionId, request, ct));

    [HttpGet("question-bank")]
    public async Task<ActionResult<QuestionBankResponse>> GetQuestionBank(int offeringId, CancellationToken ct) =>
        FromResult(await service.GetQuestionBankAsync(offeringId, ct));

    [HttpPost("question-bank")]
    public async Task<ActionResult<QuestionBankItemDto>> CreateQuestion(
        int offeringId, [FromBody] CreateQuestionBankItemRequest request, CancellationToken ct) =>
        FromResult(await service.CreateQuestionAsync(offeringId, request, ct));

    [HttpPost("question-bank/{itemId:int}/usages")]
    public async Task<ActionResult<QuestionBankItemDto>> AddUsage(
        int offeringId, int itemId, [FromBody] AddQuestionUsageRequest request, CancellationToken ct) =>
        FromResult(await service.AddUsageAsync(offeringId, itemId, request, ct));
}

/// <summary>Server error log for faculty management (Dekanlık) and the system administrator.</summary>
[Route("api/error-logs")]
[Authorize(Policy = Policies.FacultyManagementOrSystemAdmin)]
public sealed class ErrorLogsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ErrorLogDto>>> List(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await db.ErrorLogs.CountAsync(ct);
        var items = await db.ErrorLogs.AsNoTracking()
            .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new ErrorLogDto(e.Id, e.OccurredAt, e.Method, e.Path, e.StatusCode, e.ExceptionType, e.Message, e.TraceId, e.UserId))
            .ToListAsync(ct);
        return Ok(new PagedResult<ErrorLogDto>(items, page, pageSize, total));
    }
}
