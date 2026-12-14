using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Ai;

namespace SelcukSDS.Api.Services.SystemAdmin;

public enum AiKeySource
{
    None,
    Environment,
    AdminScreen
}

/// <summary>
/// Yapay zekâ anahtarı ve modelinin çalışma anındaki değeri. Sistem Admini ekranından girilen, veritabanında şifreli
/// tutulan anahtar önceliklidir (anahtar sunucuya erişmeden değiştirilebilsin); yoksa ortam değişkeni (Gemini__ApiKey)
/// kullanılır. Değerler bellekte önbelleğe alınır ve ekrandan kaydedildiğinde yenilenir.
/// </summary>
public sealed class AiRuntimeSettings(IServiceScopeFactory scopes, IOptions<GeminiOptions> options, SettingsProtector protector)
{
    public const string ApiKeySetting = "Ai.GeminiApiKey";
    public const string ModelSetting = "Ai.Model";

    private readonly object _gate = new();
    private bool _loaded;
    private string? _storedKey;
    private string? _storedModel;
    private bool _storedKeyUnreadable;

    public AiKeySource KeySource
    {
        get
        {
            EnsureLoaded();
            if (!string.IsNullOrWhiteSpace(_storedKey)) return AiKeySource.AdminScreen;
            return string.IsNullOrWhiteSpace(options.Value.ApiKey) ? AiKeySource.None : AiKeySource.Environment;
        }
    }

    public string? ApiKey
    {
        get
        {
            EnsureLoaded();
            if (!string.IsNullOrWhiteSpace(_storedKey)) return _storedKey;
            return string.IsNullOrWhiteSpace(options.Value.ApiKey) ? null : options.Value.ApiKey;
        }
    }

    public string Model
    {
        get
        {
            EnsureLoaded();
            if (!string.IsNullOrWhiteSpace(_storedModel)) return _storedModel.Trim();
            return string.IsNullOrWhiteSpace(options.Value.Model) ? GeminiOptions.DefaultModel : options.Value.Model.Trim();
        }
    }

    /// <summary>Kayıtlı anahtar var ama mevcut ortam anahtarıyla çözülemiyor (Secrets/JWT anahtarı değişmiş).</summary>
    public bool StoredKeyUnreadable
    {
        get { EnsureLoaded(); return _storedKeyUnreadable; }
    }

    public string? MaskedKey => ApiKey is { Length: > 0 } k ? new string('•', 8) + (k.Length > 4 ? k[^4..] : string.Empty) : null;

    public void Invalidate()
    {
        lock (_gate) _loaded = false;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        lock (_gate)
        {
            if (_loaded) return;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rows = db.SystemSettings.AsNoTracking()
                    .Where(s => s.Key == ApiKeySetting || s.Key == ModelSetting)
                    .ToList();
                var key = rows.FirstOrDefault(r => r.Key == ApiKeySetting);
                _storedKey = key is null ? null : protector.Unprotect(key.Value);
                _storedKeyUnreadable = key is not null && _storedKey is null;
                _storedModel = rows.FirstOrDefault(r => r.Key == ModelSetting)?.Value;
            }
            catch (Exception)
            {
                // Veritabanı henüz hazır değilse (ilk açılış) ortam değerleriyle devam edilir.
                _storedKey = null;
                _storedModel = null;
            }

            _loaded = true;
        }
    }
}
