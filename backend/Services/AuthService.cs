using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public interface IAuthService
{
    Task<ServiceResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default);

    Task<ServiceResult<LoginResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default);

    /// <summary>Kullanıcı varsa ve bekleyen talebi yoksa yeni bir <c>Pending</c> talep oluşturur. Hesap varlığını dışarı sızdırmaz.</summary>
    Task RequestPasswordResetAsync(string email, CancellationToken ct = default);

    Task<ServiceResult<UserInfoDto>> GetUserInfoAsync(int userId, CancellationToken ct = default);
}

public sealed class AuthService(
    AppDbContext db,
    IPasswordHasher hasher,
    IJwtTokenService tokenService,
    ILogger<AuthService> logger) : IAuthService
{
    // Var olmayan kullanıcılar için de BCrypt doğrulaması yaparak zamanlama farkını azaltır.
    private static readonly Lazy<string> DummyHash = new(() => BCrypt.Net.BCrypt.HashPassword("dummy-password-1", 11));

    private const string InvalidCredentials = "E-posta veya şifre hatalı.";

    public async Task<ServiceResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = EmailNormalizer.Normalize(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null || !user.IsActive)
        {
            hasher.Verify(request.Password, DummyHash.Value);
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, InvalidCredentials);
        }

        if (!hasher.Verify(request.Password, user.PasswordHash))
        {
            logger.LogWarning("Başarısız giriş denemesi: kullanıcı {UserId}", user.Id);
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, InvalidCredentials);
        }

        if (user.MustChangePassword && user.TempPasswordExpiresAt is { } expiresAt && expiresAt < DateTime.UtcNow)
        {
            return ServiceResult<LoginResponse>.Fail(
                ServiceErrorType.Unauthorized,
                "Geçici şifrenizin süresi doldu. Lütfen yeni bir şifre sıfırlama talebi oluşturun.",
                ErrorCodes.TempPasswordExpired);
        }

        return ServiceResult<LoginResponse>.Ok(await BuildLoginResponseAsync(user, ct));
    }

    public async Task<ServiceResult<LoginResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, "Kullanıcı bulunamadı.");
        }

        if (!hasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Mevcut şifre hatalı.");
        }

        if (request.NewPassword != request.ConfirmNewPassword)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Yeni şifreler eşleşmiyor.");
        }

        if (PasswordRules.Validate(request.NewPassword) is { } policyError)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, policyError);
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Yeni şifre mevcut şifreyle aynı olamaz.");
        }

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.MustChangePassword = false;
        user.TempPasswordExpiresAt = null;
        user.SecurityStamp = SecurityStamps.New();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Kullanıcı {UserId} şifresini değiştirdi.", user.Id);
        return ServiceResult<LoginResponse>.Ok(await BuildLoginResponseAsync(user, ct));
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        var normalized = EmailNormalizer.Normalize(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized && u.IsActive, ct);
        if (user is null)
        {
            logger.LogInformation("Kayıtlı olmayan veya pasif hesap için şifre sıfırlama talebi yok sayıldı.");
            return;
        }

        var hasPending = await db.PasswordResetRequests
            .AnyAsync(r => r.UserId == user.Id && r.Status == PasswordResetStatus.Pending, ct);
        if (hasPending)
        {
            return;
        }

        db.PasswordResetRequests.Add(new PasswordResetRequest
        {
            UserId = user.Id,
            RequestDate = DateTime.UtcNow,
            Status = PasswordResetStatus.Pending
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Kullanıcı {UserId} için şifre sıfırlama talebi oluşturuldu.", user.Id);
    }

    public async Task<ServiceResult<UserInfoDto>> GetUserInfoAsync(int userId, CancellationToken ct = default)
    {
        var info = await ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == userId)).FirstOrDefaultAsync(ct);
        return info is null
            ? ServiceResult<UserInfoDto>.Fail(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.")
            : ServiceResult<UserInfoDto>.Ok(info);
    }

    public static IQueryable<UserInfoDto> ProjectUserInfo(IQueryable<User> query) =>
        query.Select(u => new UserInfoDto(
            u.Id,
            u.PersonnelId,
            u.FullName,
            u.Email,
            u.Title,
            u.HomeDepartmentId,
            u.HomeDepartment != null ? u.HomeDepartment.Name : null,
            u.MustChangePassword,
            u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement),
            u.IsSystemAdmin,
            u.OnboardingTourHidden));

    private async Task<LoginResponse> BuildLoginResponseAsync(User user, CancellationToken ct)
    {
        var info = await ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == user.Id)).FirstAsync(ct);
        var (token, expiresAt) = tokenService.CreateToken(user, info.IsFacultyManagement, info.IsSystemAdmin);
        return new LoginResponse(token, expiresAt, user.MustChangePassword, info);
    }
}
