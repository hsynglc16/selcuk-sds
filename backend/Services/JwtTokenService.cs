using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 imza anahtarı (en az 32 bayt).</summary>
    public string Key { get; set; } = string.Empty;

    public string Issuer { get; set; } = "SelcukSDS";

    public string Audience { get; set; } = "SelcukSDS.Client";

    public int ExpiryMinutes { get; set; } = 480;

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(Key));

    public void EnsureValid()
    {
        if (Encoding.UTF8.GetByteCount(Key) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Key yapılandırması eksik ya da çok kısa (en az 32 bayt olmalı). " +
                "Ortam değişkeni Jwt__Key veya appsettings ile ayarlayın.");
        }
    }
}

public interface IJwtTokenService
{
    (string Token, DateTime ExpiresAt) CreateToken(User user, bool isFacultyManagement, bool isSystemAdmin = false);
}

public sealed class JwtTokenService(IOptions<JwtOptions> options) : IJwtTokenService
{
    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public (string Token, DateTime ExpiresAt) CreateToken(User user, bool isFacultyManagement, bool isSystemAdmin = false)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.ExpiryMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(_options.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [AppClaimTypes.UserId] = user.Id.ToString(),
                [AppClaimTypes.Name] = user.FullName,
                [AppClaimTypes.Email] = user.Email,
                [AppClaimTypes.SecurityStamp] = user.SecurityStamp,
                [AppClaimTypes.FacultyManagement] = isFacultyManagement ? "true" : "false",
                [AppClaimTypes.SystemAdmin] = isSystemAdmin ? "true" : "false",
                [AppClaimTypes.PersonnelId] = user.PersonnelId,
                [AppClaimTypes.MustChangePassword] = user.MustChangePassword,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N")
            }
        };

        return (_handler.CreateToken(descriptor), expires);
    }
}
