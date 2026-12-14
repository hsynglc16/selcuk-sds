using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>One staff card of the university phone directory (selcuk.edu.tr/icerik/telefon-rehberi).</summary>
public sealed record StaffDirectoryEntry(string? Title, string FullName, string Email, string? ProfileUrl, string? Unit, string? Location)
{
    /// <summary>Administrative duty shown under the name, e.g. "Bölüm Başkanı - Bilgisayar Donanımı A.B.D. Başkanı" (no parentheses).</summary>
    public string? Role { get; init; }
}

public interface IStaffDirectory
{
    /// <summary>
    /// Staff of the Technology Faculty departments and the service units that teach its common courses,
    /// keyed by <see cref="InstructorNames.MatchKey"/>. Throws <see cref="BolognaUnavailableException"/> when the site is down.
    /// </summary>
    Task<IReadOnlyDictionary<string, StaffDirectoryEntry>> LoadAsync(CancellationToken ct);
}

/// <summary>Pure parsers for the directory pages. Never invents data: a card without a readable e-mail is skipped.</summary>
public static partial class StaffDirectoryParser
{
    [GeneratedRegex(@"href=""/icerik/telefon-rehberi/birim/(?<id>\d+)""[^>]*>(?<n>[\s\S]{0,300}?)</a>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex UnitLinkRx();

    [GeneratedRegex(@"<li[^>]*class=""phone-dir-card""[^>]*>(?<c>[\s\S]*?)</li>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex CardRx();

    [GeneratedRegex(@"<a[^>]*href=""(?<href>/icerik/personelbilgi/[^""]+)""[^>]*>(?<n>[\s\S]*?)</a>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex NameLinkRx();

    [GeneratedRegex(@"<span[^>]*phone-dir-card__inline-unvan[^>]*>(?<t>[\s\S]*?)</span>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TitleRx();

    [GeneratedRegex(@"href=""mailto:(?<e>[^""?]+)""", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex MailRx();

    [GeneratedRegex(@"class=""phone-dir-card__(?<k>dept|location|role)""[^>]*>(?<v>[\s\S]*?)</div>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex FieldRx();

    [GeneratedRegex(@"^[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailRx();

    /// <summary>Unit links of the directory index: (unit id, unit name).</summary>
    public static IReadOnlyList<(string Id, string Name)> ParseUnits(string html)
    {
        var result = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(html)) return result;
        foreach (Match m in UnitLinkRx().Matches(html))
        {
            var name = BolognaHtmlParser.Text(m.Groups["n"].Value);
            if (name.Length > 0) result.Add((m.Groups["id"].Value, name));
        }

        return result;
    }

    public static IReadOnlyList<StaffDirectoryEntry> ParseUnitPage(string html, string baseUrl)
    {
        var result = new List<StaffDirectoryEntry>();
        if (string.IsNullOrWhiteSpace(html)) return result;

        foreach (Match card in CardRx().Matches(html))
        {
            var body = card.Groups["c"].Value;
            var link = NameLinkRx().Match(body);
            var mail = MailRx().Match(body);
            if (!link.Success || !mail.Success) continue;

            var email = WebUtility.HtmlDecode(mail.Groups["e"].Value).Trim().ToLowerInvariant();
            if (!EmailRx().IsMatch(email)) continue;

            var title = TitleRx().Match(link.Groups["n"].Value);
            var name = BolognaHtmlParser.Text(TitleRx().Replace(link.Groups["n"].Value, " "));
            if (name.Length == 0) continue;

            string? dept = null, location = null, role = null;
            foreach (Match f in FieldRx().Matches(body))
            {
                var value = BolognaHtmlParser.Text(f.Groups["v"].Value);
                switch (f.Groups["k"].Value.ToLowerInvariant())
                {
                    case "dept": dept = value; break;
                    case "role": role = value.Trim().TrimStart('(').TrimEnd(')').Trim(); break;
                    default: location = value; break;
                }
            }

            result.Add(new StaffDirectoryEntry(
                title.Success ? NullIfEmpty(BolognaHtmlParser.Text(title.Groups["t"].Value)) : null,
                InstructorNames.TitleCase(name),
                email,
                baseUrl.TrimEnd('/') + WebUtility.HtmlDecode(link.Groups["href"].Value),
                NullIfEmpty(dept),
                NullIfEmpty(location)) { Role = NullIfEmpty(role) });
        }

        return result;
    }

    /// <summary>Keys entries by matching name; on a name clash the Technology Faculty entry wins, then the first one.</summary>
    public static Dictionary<string, StaffDirectoryEntry> Index(IEnumerable<StaffDirectoryEntry> entries)
    {
        var map = new Dictionary<string, StaffDirectoryEntry>();
        foreach (var entry in entries)
        {
            var key = InstructorNames.MatchKey(entry.FullName);
            if (key.Length == 0) continue;
            if (!map.TryGetValue(key, out var existing) || (!IsTechnology(existing) && IsTechnology(entry)))
            {
                map[key] = entry;
            }
        }

        return map;
    }

    /// <summary>Technology Faculty dean: the duty before the first " - " is exactly "Dekan" (not "Dekan Yardımcısı").</summary>
    public static bool IsTechnologyDean(StaffDirectoryEntry e) => IsTechnology(e) && MainDuty(e) == "DEKAN";

    /// <summary>Technology Faculty department head: main duty exactly "Bölüm Başkanı" (not a deputy or an A.B.D. head).</summary>
    public static bool IsTechnologyDepartmentHead(StaffDirectoryEntry e) => IsTechnology(e) && MainDuty(e) == "BOLUM BASKANI";

    private static string MainDuty(StaffDirectoryEntry e)
    {
        if (string.IsNullOrWhiteSpace(e.Role)) return string.Empty;
        var main = e.Role.Split(" - ", 2)[0];
        return string.Join(' ', BolognaHtmlParser.Fold(main).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool IsTechnology(StaffDirectoryEntry e) =>
        e.Location?.Contains("Teknoloji Fakültesi", StringComparison.OrdinalIgnoreCase) == true;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

/// <summary>Reads the public phone directory of selcuk.edu.tr. Results are cached for a few hours.</summary>
public sealed class StaffDirectoryClient(HttpClient http, IMemoryCache cache, ILogger<StaffDirectoryClient> logger) : IStaffDirectory
{
    public const string BaseUrl = "https://selcuk.edu.tr";
    private const string CacheKey = "staff-directory:v2";
    private const int MaxParallelRequests = 4;

    /// <summary>The directory is slow at times (the index page has taken 20–60 s); a shorter limit reported it as down.</summary>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Technology Faculty department units (telefon-rehberi/birim/{id}): BM, EEM, MM, MEK, MMM. Read directly when the
    /// directory index does not load, so the dean and department heads can still be found.
    /// </summary>
    internal static readonly string[] FallbackUnitIds = ["6465", "6467", "6469", "6466", "6468"];

    /// <summary>The five Technology Faculty departments plus units that teach their common/service courses.</summary>
    internal static readonly string[] UnitNames =
    [
        "Bilgisayar Mühendisliği", "Elektrik-Elektronik Mühendisliği", "Makine Mühendisliği", "Mekatronik Mühendisliği",
        "Metalurji ve Malzeme Mühendisliği", "Matematik", "Fizik", "Kimya", "Yabancı Diller",
        "Türk Dili Bölümü Başkanlığı", "Atatürk İlkeleri ve İnkılap Tarihi Bölüm Başkanlığı"
    ];

    public async Task<IReadOnlyDictionary<string, StaffDirectoryEntry>> LoadAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyDictionary<string, StaffDirectoryEntry>? cached) && cached is not null)
        {
            return cached;
        }

        List<string> units;
        var partial = false;
        try
        {
            units = StaffDirectoryParser.ParseUnits(await GetAsync($"{BaseUrl}/icerik/telefon-rehberi", ct))
                .Where(u => UnitNames.Contains(u.Name, StringComparer.OrdinalIgnoreCase))
                .Select(u => u.Id)
                .Distinct()
                .ToList();
            if (units.Count == 0) throw new BolognaUnavailableException("Personel rehberinde birim bulunamadı.");
        }
        catch (BolognaUnavailableException ex)
        {
            logger.LogWarning(ex, "Staff directory index could not be read; reading the Technology Faculty department units directly.");
            units = [.. FallbackUnitIds];
            partial = true;
        }

        var failed = 0;

        var entries = new List<StaffDirectoryEntry>();
        using var gate = new SemaphoreSlim(MaxParallelRequests);
        var pages = await Task.WhenAll(units.Select(async id =>
        {
            await gate.WaitAsync(ct);
            try
            {
                return StaffDirectoryParser.ParseUnitPage(await GetAsync($"{BaseUrl}/icerik/telefon-rehberi/birim/{id}", ct), BaseUrl);
            }
            catch (BolognaUnavailableException ex)
            {
                logger.LogWarning(ex, "Staff directory unit {Unit} could not be read.", id);
                Interlocked.Increment(ref failed);
                return (IReadOnlyList<StaffDirectoryEntry>)[];
            }
            finally
            {
                gate.Release();
            }
        }));
        foreach (var page in pages) entries.AddRange(page);
        if (failed == units.Count)
        {
            throw new BolognaUnavailableException("Personel rehberine ulaşılamadı.");
        }

        IReadOnlyDictionary<string, StaffDirectoryEntry> index = StaffDirectoryParser.Index(entries);
        if (index.Count > 0)
        {
            // A partial read (index down) is kept briefly so the full directory is tried again soon.
            cache.Set(CacheKey, index, partial ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(6));
        }

        logger.LogInformation("Staff directory loaded: {Units} units, {Entries} people.", units.Count, index.Count);
        return index;
    }

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new BolognaUnavailableException($"Personel rehberi HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync(cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new BolognaUnavailableException("Personel rehberine ulaşılamadı.", ex);
        }
    }
}
