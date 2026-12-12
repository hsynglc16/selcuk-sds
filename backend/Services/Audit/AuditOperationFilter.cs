using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Services.Audit;

/// <summary>
/// Marks an exam/course write action whose successful completion is written to the audit log (hoca geri bildirimi madde 8).
/// The row carries the acting user's own id, so an assistant's operations are recorded under the assistant.
/// No student names or scores are written (KVKK); only the operation, the exam/course and the route ids.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AuditOperationAttribute(string action) : Attribute
{
    public string Action { get; } = action;
}

public sealed class AuditOperationFilter(IAuditLogger audit, AppDbContext db, ILogger<AuditOperationFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        var marker = context.ActionDescriptor.EndpointMetadata.OfType<AuditOperationAttribute>().FirstOrDefault();
        if (marker is null || executed.Exception is not null && !executed.ExceptionHandled || !IsSuccess(executed.Result))
        {
            return;
        }

        var scope = context.HttpContext.Items[ScopeAuthorizationFilter.ContextItemKey] as OfferingContext;
        var routeValues = context.RouteData.Values
            .Where(kv => kv.Key.EndsWith("Id", StringComparison.Ordinal))
            .ToDictionary(kv => kv.Key, kv => Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture));
        var hasExam = routeValues.TryGetValue("examId", out var examId);

        try
        {
            audit.Record(marker.Action, hasExam ? nameof(Exam) : nameof(CourseOffering),
                hasExam ? examId! : (object?)scope?.OfferingId ?? string.Empty,
                newValues: routeValues.Count > 0 ? routeValues : null,
                departmentId: scope?.DepartmentId, offeringId: scope?.OfferingId);
            await db.SaveChangesAsync(context.HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The business change already succeeded; a failed audit write must not turn it into an error for the user.
            logger.LogError(ex, "Denetim kaydı yazılamadı ({Action}).", marker.Action);
        }
    }

    private static bool IsSuccess(IActionResult? result) => result switch
    {
        ObjectResult o => o.StatusCode is null or >= 200 and < 300,
        StatusCodeResult s => s.StatusCode is >= 200 and < 300,
        FileResult => true,
        EmptyResult => true,
        _ => false
    };
}
