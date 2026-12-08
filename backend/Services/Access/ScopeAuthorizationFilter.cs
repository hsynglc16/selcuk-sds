using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Overrides the default permission the scope filter demands for this action.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ScopePermissionAttribute(Permission permission) : Attribute
{
    public Permission Permission { get; } = permission;
}

/// <summary>In a Closed term the action is allowed for the responsible instructor (reason required by the action).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowClosedTermCorrectionAttribute : Attribute;

/// <summary>
/// Global, fail-closed guard for every action that has an <c>examId</c> or <c>offeringId</c> route value.
/// GET/HEAD → ViewOffering; other methods → EditExam unless [ScopePermission] says otherwise.
/// Not visible → 404; visible but not allowed → 403 FORBIDDEN_SCOPE; allowed in an Active term → 409 TERM_LOCKED.
/// </summary>
public sealed class ScopeAuthorizationFilter(IAccessScopeService access) : IAsyncAuthorizationFilter
{
    public const string ContextItemKey = "sds.offering-context";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.Result is not null || context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var ct = context.HttpContext.RequestAborted;
        OfferingContext? scope;
        if (TryGetInt(context.RouteData, "examId", out var examId))
        {
            scope = await access.GetExamContextAsync(examId, ct);
        }
        else if (TryGetInt(context.RouteData, "offeringId", out var offeringId))
        {
            scope = await access.GetOfferingContextAsync(offeringId, ct);
        }
        else
        {
            return;
        }

        var profile = scope is null ? null : await access.GetProfileAsync(ct);
        if (scope is null || !AccessRules.IsAllowed(profile!, Permission.ViewOffering, scope.ToTarget()))
        {
            context.Result = Problem(StatusCodes.Status404NotFound, "Kayıt bulunamadı", "İstenen kayıt bulunamadı.", null);
            return;
        }

        var metadata = context.ActionDescriptor.EndpointMetadata;
        var method = context.HttpContext.Request.Method;
        var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        var permission = metadata.OfType<ScopePermissionAttribute>().FirstOrDefault()?.Permission
            ?? (isRead ? Permission.ViewOffering : Permission.EditExam);

        if (scope.TermStatus == TermStatus.Closed && metadata.OfType<AllowClosedTermCorrectionAttribute>().Any())
        {
            permission = Permission.CorrectScoreInClosedTerm;
        }

        var target = scope.ToTarget();
        if (!AccessRules.IsAllowed(profile!, permission, target))
        {
            context.Result = AccessRules.IsBlockedOnlyByTerm(profile!, permission, target)
                ? Problem(StatusCodes.Status409Conflict, "Dönem kilitli", "Dönemin durumu bu işleme izin vermiyor.", ErrorCodes.TermLocked)
                : Problem(StatusCodes.Status403Forbidden, "Erişim engellendi", "Bu işlem için yetkiniz yok.", ErrorCodes.ForbiddenScope);
            return;
        }

        context.HttpContext.Items[ContextItemKey] = scope;
    }

    private static bool TryGetInt(RouteData routeData, string key, out int value)
    {
        value = 0;
        return routeData.Values.TryGetValue(key, out var raw) &&
               int.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static ObjectResult Problem(int status, string title, string detail, string? code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        return new ObjectResult(problem) { StatusCode = status };
    }
}
