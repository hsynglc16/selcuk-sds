using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Common;

[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected const string NoPermissionMessage = "Bu işlem için yetkiniz yok.";
    protected const string TermLockedMessage = "Dönemin durumu bu işleme izin vermiyor.";

    protected ActionResult Failure(ServiceErrorType type, string message, string? code = null)
    {
        var (status, title) = type switch
        {
            ServiceErrorType.Validation => (StatusCodes.Status400BadRequest, "Geçersiz istek"),
            ServiceErrorType.NotFound => (StatusCodes.Status404NotFound, "Kayıt bulunamadı"),
            ServiceErrorType.Conflict => (StatusCodes.Status409Conflict, "Çakışma"),
            ServiceErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Kimlik doğrulanamadı"),
            ServiceErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Erişim engellendi"),
            ServiceErrorType.Upstream => (StatusCodes.Status502BadGateway, "Dış servis hatası"),
            _ => (StatusCodes.Status400BadRequest, "Geçersiz istek")
        };

        var result = Problem(detail: message, statusCode: status, title: title);
        if (code is not null && result is ObjectResult { Value: ProblemDetails problem })
        {
            problem.Extensions["code"] = code;
        }

        return result;
    }

    protected ActionResult ValidationFailure(IEnumerable<string> errors)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["errors"] = errors.ToArray()
        })
        {
            Title = "Doğrulama hatası",
            Status = StatusCodes.Status400BadRequest
        };
        return BadRequest(problem);
    }

    protected ActionResult<T> FromResult<T>(ServiceResult<T> result) =>
        result.IsSuccess ? Ok(result.Value) : Failure(result.ErrorType!.Value, result.Error!, result.Code);

    /// <summary>İzin yoksa 403 FORBIDDEN_SCOPE, yalnızca dönem engelliyorsa 409 TERM_LOCKED döner; izin varsa null.</summary>
    protected async Task<ActionResult?> EnsureAsync(
        IAccessScopeService access, Permission permission, AccessTarget target, CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        if (AccessRules.IsAllowed(profile, permission, target))
        {
            return null;
        }

        return AccessRules.IsBlockedOnlyByTerm(profile, permission, target)
            ? Failure(ServiceErrorType.Conflict, TermLockedMessage, ErrorCodes.TermLocked)
            : Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
    }
}
