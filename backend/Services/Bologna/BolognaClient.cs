namespace SelcukSDS.Api.Services.Bologna;

public sealed class BolognaUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IBolognaClient
{
    /// <summary>The program's "Ders Planı" page: <c>/{programId}/dersler</c> on the configured site.</summary>
    Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct);

    /// <summary>Same page on an explicit site address (System Admin "Bağlantıyı test et").</summary>
    Task<string> GetCourseListHtmlAsync(string baseUrl, string programId, CancellationToken ct);

    /// <summary>Course detail fragment; <paramref name="bolognaCourseId"/> is the list row's <c>data-hash</c>.</summary>
    Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct);

    /// <summary>The program's "Hakkında" page: <c>/{programId}/hakkinda</c> (department head lookup).</summary>
    Task<string> GetProgramAboutHtmlAsync(string programId, CancellationToken ct);
}

/// <summary>
/// HTTP access to the Bologna site. The address comes from <see cref="BolognaSourceSettings"/> (System Admin screen,
/// default bolognayeni.selcuk.edu.tr). No caching: every import reads the live site.
/// </summary>
public sealed class BolognaClient(HttpClient http, BolognaSourceSettings source) : IBolognaClient
{
    public Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct) =>
        GetAsync(BolognaPrograms.CourseListUrl(source.BaseUrl, programId), ct);

    public Task<string> GetCourseListHtmlAsync(string baseUrl, string programId, CancellationToken ct) =>
        GetAsync(BolognaPrograms.CourseListUrl(baseUrl, programId), ct);

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct) =>
        GetAsync($"{source.BaseUrl}/ajax/ajax_course_details.php?hash={Uri.EscapeDataString(bolognaCourseId)}", ct);

    public Task<string> GetProgramAboutHtmlAsync(string programId, CancellationToken ct) =>
        GetAsync(BolognaPrograms.AboutUrl(source.BaseUrl, programId), ct);

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var response = await http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new BolognaUnavailableException($"Bologna HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync(cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new BolognaUnavailableException("Bologna sitesine ulaşılamadı.", ex);
        }
    }
}

/// <summary>
/// Program ids of bolognayeni.selcuk.edu.tr: the first path segment of a program page, e.g.
/// <c>teknoloji_fakultesi-bilgisayar_muhendisligi</c> in <c>/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler</c>.
/// </summary>
public static class BolognaPrograms
{
    /// <summary>Built-in site address, used until the System Admin sets another one.</summary>
    public const string DefaultBaseUrl = "https://bolognayeni.selcuk.edu.tr";

    /// <summary>Technology Faculty programs: old bologna.selcuk.edu.tr id → new site id.</summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyIds = new Dictionary<string, string>
    {
        ["teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans"] = "teknoloji_fakultesi-bilgisayar_muhendisligi",
        ["teknoloji-elektrik_elektronik_muhendisligi-elektrik_elektronik_muhendisligi-lisans"] = "teknoloji_fakultesi-elektrikelektronik_muhendisligi",
        ["teknoloji-makine_muhendisligi-makine_muhendisligi-lisans"] = "teknoloji_fakultesi-makine_muhendisligi",
        ["teknoloji-mekatronik_muhendisligi-mekatronik_muhendisligi-lisans"] = "teknoloji_fakultesi-mekatronik_muhendisligi",
        ["teknoloji-metalurji_ve_malzeme_muhendisligi-metalurji_ve_malzeme_muhendisligi-lisans"] = "teknoloji_fakultesi-metalurji_ve_malzeme_muhendisligi"
    };

    /// <summary>Maps a known old-site id to its new id; anything else is returned unchanged.</summary>
    public static string Normalize(string programId)
    {
        var id = programId.Trim();
        return LegacyIds.TryGetValue(id, out var mapped) ? mapped : id;
    }

    public static string CourseListUrl(string baseUrl, string programId) =>
        $"{baseUrl.TrimEnd('/')}/{Uri.EscapeDataString(Normalize(programId))}/dersler";

    public static string AboutUrl(string baseUrl, string programId) =>
        $"{baseUrl.TrimEnd('/')}/{Uri.EscapeDataString(Normalize(programId))}/hakkinda";
}
