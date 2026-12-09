using Microsoft.AspNetCore.Diagnostics;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Common;

/// <summary>
/// Writes every unhandled exception to the ErrorLogs table (in a fresh scope, so a broken request DbContext does not
/// lose the record), then lets the default ProblemDetails handler write the 500 response. Only the path (no query
/// string or body) and a truncated message are stored, keeping student data out of the log (KVKK).
/// </summary>
public sealed class ErrorLogExceptionHandler(IServiceScopeFactory scopeFactory, ILogger<ErrorLogExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId;
            db.ErrorLogs.Add(new ErrorLog
            {
                Method = httpContext.Request.Method,
                Path = Truncate(httpContext.Request.Path.Value ?? string.Empty, 500),
                StatusCode = StatusCodes.Status500InternalServerError,
                ExceptionType = Truncate(exception.GetType().FullName ?? exception.GetType().Name, 200),
                Message = Truncate(exception.Message, 1000),
                TraceId = httpContext.TraceIdentifier,
                UserId = userId
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception logEx)
        {
            logger.LogError(logEx, "Hata kaydı veritabanına yazılamadı.");
        }

        return false;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
