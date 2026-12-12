using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Data;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>
/// Address of the university's Bologna site that every import reads. Set by the System Admin
/// ("Bologna kaynak adresi", SystemSetting <see cref="BaseUrlSetting"/>); when unset the built-in default is used.
/// The value is cached in memory and refreshed when the admin screen saves it.
/// </summary>
public sealed class BolognaSourceSettings(IServiceScopeFactory scopes)
{
    public const string BaseUrlSetting = "Bologna.BaseUrl";
    public const string DefaultBaseUrl = BolognaPrograms.DefaultBaseUrl;

    private readonly object _gate = new();
    private bool _loaded;
    private string? _stored;

    /// <summary>The address in use, without a trailing slash.</summary>
    public string BaseUrl
    {
        get
        {
            EnsureLoaded();
            return _stored ?? DefaultBaseUrl;
        }
    }

    /// <summary>True when the admin screen has set an address (otherwise the default is in use).</summary>
    public bool IsCustom
    {
        get { EnsureLoaded(); return _stored is not null; }
    }

    public void Invalidate()
    {
        lock (_gate) _loaded = false;
    }

    /// <summary>
    /// Validates and normalizes an address typed by the admin: absolute http(s) URL, no query or fragment,
    /// no trailing slash. A pasted program page (…/{program}/dersler) is cut back to the site root only when
    /// it ends with "/dersler". Returns null when the address is not usable.
    /// </summary>
    public static string? Normalize(string? input) => TryNormalize(input, out var normalized, out _) ? normalized : null;

    public const string InvalidAddressMessage =
        "Geçerli bir http(s) adresi girin (ör. https://bolognayeni.selcuk.edu.tr).";

    /// <summary>Same as <see cref="Normalize"/>, with a Turkish message saying why the address was refused.</summary>
    public static bool TryNormalize(string? input, out string normalized, out string error)
    {
        normalized = string.Empty;
        error = InvalidAddressMessage;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var text = input.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            error = "Adres http:// veya https:// ile başlamalı (ör. https://bolognayeni.selcuk.edu.tr).";
            return false;
        }
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "Adres soru işareti (?) veya # içeremez; yalnızca site adresini girin (ör. https://bolognayeni.selcuk.edu.tr).";
            return false;
        }
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Adres kullanıcı adı veya şifre içeremez.";
            return false;
        }
        if (!IsPublicHost(uri))
        {
            error = "Yerel veya özel ağ adresi (localhost, 127.x, 10.x, 192.168.x vb.) kullanılamaz; Bologna sitesinin internet adresini girin.";
            return false;
        }
        if (string.IsNullOrEmpty(uri.Host) || (uri.HostNameType == UriHostNameType.Dns && !uri.Host.Contains('.')))
        {
            error = "Alan adı eksik görünüyor (ör. https://bolognayeni.selcuk.edu.tr).";
            return false;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/dersler", StringComparison.OrdinalIgnoreCase))
        {
            // ".../{program}/dersler" pasted: keep the part before the program segment.
            path = path[..path.LastIndexOf('/')];
            path = path.Length == 0 ? string.Empty : path[..path.LastIndexOf('/')];
        }

        var port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
        normalized = $"{uri.Scheme}://{uri.Host.ToLowerInvariant()}{port}{path}";
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// The server fetches this address, so local and private targets are refused (localhost, *.local/*.internal names,
    /// loopback, private, link-local and cloud metadata IP addresses).
    /// </summary>
    private static bool IsPublicHost(Uri uri)
    {
        var host = uri.IdnHost.ToLowerInvariant();
        if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) || host.EndsWith(".local", StringComparison.Ordinal)
            || host.EndsWith(".internal", StringComparison.Ordinal))
            return false;
        if (uri.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6)) return true;
        if (!System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal) return false;
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] is 0 or 10 or 127 || (b[0] == 169 && b[1] == 254) || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] is >= 64 and <= 127))
                return false;
        }
        else if (ip.Equals(System.Net.IPAddress.IPv6None) || ip.Equals(System.Net.IPAddress.IPv6Any))
        {
            return false;
        }

        return true;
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
                var value = db.SystemSettings.AsNoTracking().Where(s => s.Key == BaseUrlSetting).Select(s => s.Value).FirstOrDefault();
                _stored = Normalize(value);
            }
            catch (Exception)
            {
                // Database not ready yet (first start): use the default.
                _stored = null;
            }

            _loaded = true;
        }
    }
}
