using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Data;

namespace SelcukSDS.Api.Common;

/// <summary>
/// İşaretlenen endpoint'ler, kullanıcının şifre değiştirmesi zorunluyken de erişilebilir
/// (örn. şifre değiştirme, oturum bilgisi).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowWhilePasswordChangeRequiredAttribute : Attribute;

/// <summary>
/// Global filtre: <c>MustChangePassword = true</c> olan kullanıcıların tüm korumalı endpoint'lere erişimini engeller.
/// Durum her istekte veritabanından okunur; böylece admin şifreyi sıfırladığında eski token'lar da kısıtlanır.
/// Token'daki güvenlik damgası veritabanındakiyle uyuşmuyorsa yeniden giriş istenir.
/// </summary>
public sealed class PasswordChangeRequiredFilter(AppDbContext db) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var principal = context.HttpContext.User;
        if (principal.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var metadata = context.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return;
        }

        if (!int.TryParse(principal.FindFirstValue(AppClaimTypes.UserId), out var userId))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var state = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.MustChangePassword, u.SecurityStamp, u.IsActive })
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (state is null)
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Oturum geçersiz",
                "Kullanıcı bulunamadı. Lütfen tekrar giriş yapın.", "USER_NOT_FOUND");
            return;
        }

        if (!state.IsActive)
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Hesap pasif",
                "Hesabınız pasifleştirilmiş.", ErrorCodes.UserInactive);
            return;
        }

        if (!string.Equals(principal.FindFirstValue(AppClaimTypes.SecurityStamp), state.SecurityStamp, StringComparison.Ordinal))
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Oturum güncel değil",
                "Yetkileriniz veya şifreniz değişti. Lütfen tekrar giriş yapın.", ErrorCodes.SessionStale);
            return;
        }

        if (state.MustChangePassword && !metadata.OfType<AllowWhilePasswordChangeRequiredAttribute>().Any())
        {
            context.Result = Problem(StatusCodes.Status403Forbidden, "Şifre değişikliği gerekli",
                "Devam etmeden önce şifrenizi değiştirmelisiniz.", ErrorCodes.PasswordChangeRequired);
        }
    }

    private static ObjectResult Problem(int status, string title, string detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }
}
