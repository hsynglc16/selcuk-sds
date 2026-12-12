using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SelcukSDS.Api.Services.SystemAdmin;

/// <summary>
/// Veritabanında tutulan gizli ayarları (yapay zekâ API anahtarı) AES-GCM ile şifreler.
/// Anahtar, ortam değişkenindeki <c>Secrets__SettingsKey</c> değerinden; yoksa JWT imzalama anahtarından HKDF ile türetilir.
/// Böylece veritabanı yedeği tek başına ele geçse bile anahtar okunamaz. Ortam anahtarı değişirse kayıtlı değer yeniden girilmelidir.
/// </summary>
public sealed class SettingsProtector
{
    private const string Prefix = "v1:";
    private readonly byte[] _key;

    public SettingsProtector(IConfiguration configuration, IOptions<JwtOptions> jwt)
    {
        var secret = configuration["Secrets:SettingsKey"];
        if (string.IsNullOrWhiteSpace(secret)) secret = jwt.Value.Key;
        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret ?? string.Empty), 32,
            info: Encoding.UTF8.GetBytes("selcuk-sds/system-settings"));
    }

    public SettingsProtector(string secret)
    {
        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32,
            info: Encoding.UTF8.GetBytes("selcuk-sds/system-settings"));
    }

    public string Protect(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, data, cipher, tag);
        return Prefix + Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    /// <summary>Çözülemezse (ortam anahtarı değişmiş) null döner.</summary>
    public string? Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var raw = Convert.FromBase64String(stored[Prefix.Length..]);
            var nonce = raw[..12];
            var tag = raw[12..28];
            var cipher = raw[28..];
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}
