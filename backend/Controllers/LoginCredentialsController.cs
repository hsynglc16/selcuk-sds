using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Email;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Bölüm Paneli → Kullanıcılar: seçilen personele tek kullanımlık, 48 saat geçerli giriş bilgisi. SMTP yapılandırılmışsa
/// şifre kişinin kayıtlı e-postasına gider; yapılandırılmamışsa (veya adres doğrulanmamışsa, gönderim başarısızsa)
/// şifre yanıtta bir kez döner ve başkan CSV/PDF liste olarak indirir. Kimse yeni şifresi başkana ulaşmadan eski
/// şifresini kaybetmez.
/// </summary>
[Route("api/users")]
public sealed class LoginCredentialsController(
    AppDbContext db,
    IAccessScopeService access,
    ITemporaryPasswordService temporaryPasswords,
    IEmailSender email,
    IAuditLogger audit,
    ICurrentUser currentUser,
    ILogger<LoginCredentialsController> logger) : ApiControllerBase
{
    public const int MaxUsersPerRequest = 200;

    /// <summary>Turkey is a fixed UTC+3 (no DST); avoids depending on tzdata in the container.</summary>
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    /// <summary>Gönderim yöntemi: SMTP varsa e-posta, yoksa indirilecek liste. Yalnızca bölüm başkanı.</summary>
    [HttpGet("credential-delivery")]
    public async Task<ActionResult<CredentialDeliveryDto>> Delivery(CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        if (profile.HeadOfDepartmentIds.Count == 0)
        {
            return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
        }

        return Ok(new CredentialDeliveryDto(email.IsConfigured, (int)TemporaryPasswordService.SingleUseLifetime.TotalHours));
    }

    [HttpPost("send-login-credentials")]
    public async Task<ActionResult<SendLoginCredentialsResponse>> Send([FromBody] SendLoginCredentialsRequest request, CancellationToken ct)
    {
        var ids = (request.UserIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Failure(ServiceErrorType.Validation, "En az bir personel seçin.");
        }

        if (ids.Count > MaxUsersPerRequest)
        {
            return Failure(ServiceErrorType.Validation, $"Tek seferde en fazla {MaxUsersPerRequest} kişiye giriş bilgisi gönderilebilir.");
        }

        var users = await db.Users.Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).ToListAsync(ct);
        if (users.Count != ids.Count)
        {
            return Failure(ServiceErrorType.NotFound, "Seçilen kullanıcılardan biri bulunamadı.");
        }

        // Fail closed: one id outside the head's scope rejects the whole request and changes nothing.
        foreach (var user in users)
        {
            if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: user.HomeDepartmentId), ct) is { } denied)
            {
                return denied;
            }
        }

        var actorId = currentUser.RequireUserId();
        var institutional = await db.Users.Where(UserAccounts.ProtectedFromHeads)
            .Where(u => ids.Contains(u.Id) && u.Id != actorId)
            .AnyAsync(ct);
        if (institutional)
        {
            return Failure(ServiceErrorType.Forbidden,
                "Bölüm başkanı, başkan adayı ve Dekanlık hesaplarına buradan giriş bilgisi gönderilemez; Dekanlık Paneli yönetir.",
                ErrorCodes.ForbiddenScope);
        }

        var emailEnabled = email.IsConfigured;
        var now = DateTime.UtcNow;
        var issued = new List<(User User, string Password, bool ByEmail)>();
        var results = new List<LoginCredentialResultDto>();
        foreach (var user in users)
        {
            if (user.Id == actorId || !user.IsActive)
            {
                results.Add(new LoginCredentialResultDto(user.Id, user.FullName, user.Email, LoginCredentialStatus.Skipped,
                    user.Id == actorId ? "Kendi hesabınız." : "Hesap pasif.", null, null));
                continue;
            }

            var password = temporaryPasswords.IssueSingleUseTo(user, now);
            var byEmail = emailEnabled && !user.EmailIsPlaceholder;
            issued.Add((user, password, byEmail));
            audit.Record(AuditActions.LoginCredentialsIssued, nameof(User), user.Id,
                newValues: new { Channel = byEmail ? "Email" : "List", user.TempPasswordExpiresAt, SingleUse = true },
                departmentId: user.HomeDepartmentId);
        }

        // Persist the new passwords before anything leaves the server.
        await db.SaveChangesAsync(ct);

        int emailed = 0, listed = 0;
        foreach (var (user, password, byEmail) in issued)
        {
            string? reason = null;
            if (byEmail)
            {
                try
                {
                    // Not the request token: once passwords are rotated, every one must reach an e-mail or the list.
                    await email.SendAsync(user.Email, "Sınav Değerlendirme Sistemi giriş bilgileriniz", Body(user, password), CancellationToken.None);
                    emailed++;
                    results.Add(new LoginCredentialResultDto(user.Id, user.FullName, user.Email, LoginCredentialStatus.Emailed,
                        null, null, user.TempPasswordExpiresAt));
                    continue;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Giriş bilgisi e-postası gönderilemedi: kullanıcı {UserId}", user.Id);
                    reason = "E-posta gönderilemedi; şifreyi kişiye siz iletin.";
                    audit.Record(AuditActions.LoginCredentialsEmailFailed, nameof(User), user.Id,
                        newValues: new { Error = ex.GetType().Name }, departmentId: user.HomeDepartmentId);
                }
            }
            else if (emailEnabled && user.EmailIsPlaceholder)
            {
                reason = "E-posta adresi doğrulanmamış (personel rehberinde bulunamadı); adresi düzeltip yeniden gönderin ya da şifreyi kişiye siz iletin.";
            }

            listed++;
            results.Add(new LoginCredentialResultDto(user.Id, user.FullName, user.Email, LoginCredentialStatus.InList,
                reason, password, user.TempPasswordExpiresAt));
        }

        await db.SaveChangesAsync(CancellationToken.None);

        var skipped = results.Count(r => r.Status == LoginCredentialStatus.Skipped);
        return Ok(new SendLoginCredentialsResponse(emailEnabled, emailed, listed, skipped,
            results.OrderBy(r => r.FullName, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), false)).ToList()));
    }

    private string Body(User user, string password)
    {
        var expires = user.TempPasswordExpiresAt!.Value + TurkeyOffset;
        var name = string.IsNullOrWhiteSpace(user.Title) ? user.FullName : $"{user.Title} {user.FullName}";
        var body = new StringBuilder()
            .AppendLine($"Sayın {name},")
            .AppendLine()
            .AppendLine("Selçuk Üniversitesi Sınav Değerlendirme Sistemi için bölüm başkanınız size yeni giriş bilgisi gönderdi.")
            .AppendLine()
            .AppendLine($"E-posta: {user.Email}")
            .AppendLine($"Tek kullanımlık şifre: {password}")
            .AppendLine($"Geçerlilik: {expires.ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR"))} (Türkiye saati) tarihine kadar, yalnızca bir girişte.");
        if (email.LoginUrl is { } url)
        {
            body.AppendLine($"Giriş sayfası: {url}");
        }

        return body
            .AppendLine()
            .AppendLine("Bu şifreyle giriş yaptığınızda yeni şifrenizi belirlemeniz istenir; mevcut şifre sorulmaz. Önceki şifreniz artık geçerli değildir.")
            .AppendLine("Şifreyi kimseyle paylaşmayın. Bu e-postayı beklemiyorsanız bölüm başkanınıza bildirin.")
            .ToString();
    }
}
