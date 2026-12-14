using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService authService, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Giriş yapar; JWT, kullanıcı rolü ve mustChangePassword bilgisini döner.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct) =>
        FromResult(await authService.LoginAsync(request, ct));

    /// <summary>
    /// Şifre değiştirir ve MustChangePassword bayrağını kaldırır. Güncel bilgilerle yeni bir JWT döner.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [AllowWhilePasswordChangeRequired]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LoginResponse>> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct) =>
        FromResult(await authService.ChangePasswordAsync(currentUser.RequireUserId(), request, ct));

    /// <summary>
    /// Zorunlu şifre değişimi (geçici veya tek kullanımlık şifreyle girişten sonra): mevcut şifre sorulmaz.
    /// Yalnızca MustChangePassword açıkken çalışır; normal değişiklik için change-password kullanılır.
    /// </summary>
    [HttpPost("set-initial-password")]
    [Authorize]
    [AllowWhilePasswordChangeRequired]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LoginResponse>> SetInitialPassword([FromBody] SetInitialPasswordRequest request, CancellationToken ct) =>
        FromResult(await authService.SetInitialPasswordAsync(currentUser.RequireUserId(), request, ct));

    /// <summary>Şifre sıfırlama talebi (Pending) oluşturur. Hesap varlığı ifşa edilmez.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status202Accepted)]
    public async Task<ActionResult<MessageResponse>> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct)
    {
        await authService.RequestPasswordResetAsync(request.Email, ct);
        return Accepted(new MessageResponse(
            "Bu e-posta adresi sistemde kayıtlıysa şifre sıfırlama talebiniz Bölüm Başkanlığına / Dekanlığa iletildi. " +
            "Talep onaylanınca size yeni bir geçici şifre iletilir; ilk girişte şifrenizi değiştirmeniz istenir."));
    }

    /// <summary>Oturumdaki kullanıcının bilgileri (şifre değişikliği zorunluyken de erişilebilir).</summary>
    [HttpGet("me")]
    [Authorize]
    [AllowWhilePasswordChangeRequired]
    [ProducesResponseType<UserInfoDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserInfoDto>> Me(CancellationToken ct) =>
        FromResult(await authService.GetUserInfoAsync(currentUser.RequireUserId(), ct));
}
