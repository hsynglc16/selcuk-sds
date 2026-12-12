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
/// Yapay zekâ anahtarı ve modelinin çalışma anındaki değeri. Ortam değişkeni (Gemini__ApiKey) önceliklidir; yoksa
/// Sistem Admini ekranından girilen, veritabanında şifreli tutulan anahtar kullanılır. Değerler bellekte önbelleğe alınır
/// ve ekrandan kaydedildiğinde yenilenir.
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
            if (!string.IsNullOrWhiteSpace(options.Value.ApiKey)) return AiKeySource.Environment;
            EnsureLoaded();
            return string.IsNullOrWhiteSpace(_storedKey) ? AiKeySource.None : AiKeySource.AdminScreen;
        }
    }

    public string? ApiKey
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(options.Value.ApiKey)) return options.Value.ApiKey;
            EnsureLoaded();
            return _storedKey;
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
