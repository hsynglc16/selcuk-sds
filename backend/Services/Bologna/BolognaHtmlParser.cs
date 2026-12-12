using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

/// <param name="BolognaCourseId">The course's detail key on bolognayeni.selcuk.edu.tr (the row's <c>data-hash</c>).</param>
/// <param name="CoordinatorName">"Koordinatör" cell as written on the site (no academic title there); null when empty.</param>
public sealed record BolognaListedCourse(
    string Code, string Name, int? Semester, decimal? Ects, CourseType? CourseType, string BolognaCourseId,
    string? CoordinatorName = null);

public enum BolognaInstructorRole { Coordinator, Instructor }

/// <summary>One row of "DERS ÖĞRETİM ÜYELERİ": the name as written on the site (upper case, no title).</summary>
public sealed record BolognaInstructor(string Name, BolognaInstructorRole Role);

public sealed record BolognaCourseDetail(int? TheoryHours, int? PracticeHours, IReadOnlyList<string> Outcomes)
{
    /// <summary>Coordinators first, then the other instructors in page order; one entry per person.</summary>
    public IReadOnlyList<BolognaInstructor> Instructors { get; init; } = [];

    public string? CoordinatorName => Instructors.FirstOrDefault(i => i.Role == BolognaInstructorRole.Coordinator)?.Name;
}

/// <summary>
/// Parses bolognayeni.selcuk.edu.tr pages: the program's "Ders Planı" page (<c>/{program}/dersler</c>) and the
/// course detail fragment (<c>/ajax/ajax_course_details.php?hash=…</c>). Pure; never invents data: anything
/// unreadable is null/empty.
/// </summary>
public static partial class BolognaHtmlParser
{
    [GeneratedRegex(@"<table[^>]*>(?<t>[\s\S]*?)</table>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TableRx();
    [GeneratedRegex(@"<tr[^>]*>(?<r>[\s\S]*?)</tr>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex RowRx();
    [GeneratedRegex(@"<td[^>]*>(?<c>[\s\S]*?)</td>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex CellRx();
    [GeneratedRegex(@"<th[^>]*>(?<c>[\s\S]*?)</th>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HeaderCellRx();
    [GeneratedRegex(@"<tbody[^>]*>(?<b>[\s\S]*?)</tbody>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex BodyRx();

    // Year card ("1. Sınıf") and season bar ("Güz Dönemi") of the course plan, in document order.
    [GeneratedRegex(@"<div[^>]*class=""[^""]*\b(?<k>card-header|bg-light)\b[^""]*""[^>]*>(?<t>[\s\S]*?)</div>",
        RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex PlanHeadingRx();
    [GeneratedRegex(@"^(?<n>\d{1,2})\s*\.\s*SINIF$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex YearRx();
    [GeneratedRegex(@"^(?<s>GUZ|BAHAR|YAZ)\s+DONEMI$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SeasonRx();

    [GeneratedRegex(@"data-hash\s*=\s*""(?<id>[A-Za-z0-9_\-]{1,128})""", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DetailHashRx();
    [GeneratedRegex(@"<a[^>]*data-hash[^>]*>(?<n>[\s\S]*?)</a>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex AnchorRx();

    [GeneratedRegex(@"Teorik\s*Saati\s*/\s*Uygulama", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HoursLabelRx();
    [GeneratedRegex(@">\s*(?<t>\d{1,2})\s*/\s*(?<p>\d{1,2})\s*<", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HoursRx();

    [GeneratedRegex(@"<div(?<a>[^>]*)>(?<d>[\s\S]*?)</div>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DivRx();
    [GeneratedRegex(@"<[^>]+>", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TagRx();
    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex WhitespaceRx();
    [GeneratedRegex(@"^(?:D\.?\s*[ÖO]\.?\s*[ÇC]\.?\s*)?\d{1,2}\.?$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OutcomeNoRx();

    private static readonly CultureInfo TrCulture = new("tr-TR");

    public static IReadOnlyList<BolognaListedCourse> ParseCourseList(string html)
    {
        var result = new List<BolognaListedCourse>();
        if (string.IsNullOrWhiteSpace(html)) return result;

        // Year/season headings in document order; each table takes the last ones seen before it.
        var headings = PlanHeadingRx().Matches(html)
            .Select(m => (m.Index, IsCard: m.Groups["k"].Value.Equals("card-header", StringComparison.OrdinalIgnoreCase),
                Text: Fold(Text(m.Groups["t"].Value))))
            .ToList();

        foreach (Match table in TableRx().Matches(html))
        {
            var tableHtml = table.Groups["t"].Value;
            var columns = ListColumns.From(tableHtml);
            if (columns is null) continue;

            int? year = null;
            string? season = null;
            foreach (var (index, isCard, text) in headings)
            {
                if (index > table.Index) break;
                if (isCard)
                {
                    // A new card starts a new block; one that is not "N. Sınıf" leaves the year unknown.
                    var y = YearRx().Match(text);
                    year = y.Success ? int.Parse(y.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
                    season = null;
                    continue;
                }

                var s = SeasonRx().Match(text);
                if (s.Success) season = s.Groups["s"].Value;
            }

            var semester = Semester(year, season);
            foreach (Match row in RowRx().Matches(tableHtml))
            {
                var rowHtml = row.Groups["r"].Value;
                var hash = DetailHashRx().Match(rowHtml);
                if (!hash.Success) continue; // e.g. "Ders bulunamadı." placeholder rows
                var cells = CellRx().Matches(rowHtml).Select(c => c.Groups["c"].Value).ToList();
                if (cells.Count <= columns.Max) continue;

                var code = Text(cells[columns.Code]).Replace(" ", string.Empty).ToUpperInvariant();
                var anchor = AnchorRx().Match(cells[columns.Name]);
                var name = Text(anchor.Success ? anchor.Groups["n"].Value : cells[columns.Name]);
                if (code.Length < 4 || name.Length == 0) continue;

                decimal? ects = decimal.TryParse(Text(cells[columns.Ects]).Replace(',', '.'),
                    NumberStyles.Number, CultureInfo.InvariantCulture, out var e) ? e : null;
                var coordinator = columns.Coordinator is int ci ? Text(cells[ci]) : string.Empty;

                result.Add(new BolognaListedCourse(code, name, semester, ects, ParseType(Text(cells[columns.Type])),
                    hash.Groups["id"].Value, coordinator.Length == 0 ? null : coordinator));
            }
        }

        return result;
    }

    public static BolognaCourseDetail ParseCourseDetail(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return new BolognaCourseDetail(null, null, []);

        // Only look after the "Teorik Saati / Uygulama Saati" label; no label means no hours.
        var label = HoursLabelRx().Match(html);
        var hours = label.Success ? HoursRx().Match(html, label.Index + label.Length) : Match.Empty;
        int? theory = hours.Success ? int.Parse(hours.Groups["t"].Value, CultureInfo.InvariantCulture) : null;
        int? practice = hours.Success ? int.Parse(hours.Groups["p"].Value, CultureInfo.InvariantCulture) : null;

        List<string>? outcomes = null;
        List<BolognaInstructor>? instructors = null;
        var previousEnd = 0;
        foreach (Match table in TableRx().Matches(html))
        {
            // A section's title sits between the previous table and this one (e.g. "Ders Öğrenim Çıktıları").
            var title = Fold(Text(html[previousEnd..table.Index]));
            previousEnd = table.Index + table.Length;
            var tableHtml = table.Groups["t"].Value;

            if (outcomes is null && title.EndsWith("DERS OGRENIM CIKTILARI", StringComparison.Ordinal) && !title.Contains("PROGRAM", StringComparison.Ordinal))
            {
                outcomes = ParseOutcomes(tableHtml);
            }
            else if (instructors is null && title.EndsWith("OGRETIM UYELERI", StringComparison.Ordinal))
            {
                instructors = ParseInstructors(tableHtml);
            }
        }

        return new BolognaCourseDetail(theory, practice, outcomes ?? []) { Instructors = instructors ?? [] };
    }

    private static List<string> ParseOutcomes(string tableHtml)
    {
        var outcomes = new List<string>();
        foreach (Match row in RowRx().Matches(BodyOf(tableHtml)))
        {
            var cells = CellRx().Matches(row.Groups["r"].Value);
            if (cells.Count < 2 || !OutcomeNoRx().IsMatch(Text(cells[0].Groups["c"].Value))) continue;
            var text = OutcomeText(cells[1].Groups["c"].Value);
            if (text.Length > 0) outcomes.Add(text);
        }

        return outcomes;
    }

    /// <summary>The Turkish statement only: the site may add an English translation in a muted second &lt;div&gt;.</summary>
    private static string OutcomeText(string cellHtml)
    {
        foreach (Match div in DivRx().Matches(cellHtml))
        {
            if (div.Groups["a"].Value.Contains("text-muted", StringComparison.OrdinalIgnoreCase)) continue;
            var text = Text(div.Groups["d"].Value);
            if (text.Length > 0) return text;
        }

        return Text(DivRx().Replace(cellHtml, m => m.Groups["a"].Value.Contains("text-muted", StringComparison.OrdinalIgnoreCase) ? " " : m.Value));
    }

    private static List<BolognaInstructor> ParseInstructors(string tableHtml)
    {
        var byKey = new Dictionary<string, BolognaInstructor>();
        var order = new List<string>();
        foreach (Match row in RowRx().Matches(BodyOf(tableHtml)))
        {
            var cells = CellRx().Matches(row.Groups["r"].Value);
            if (cells.Count < 2) continue;
            var name = Text(cells[1].Groups["c"].Value);
            if (name.Length == 0) continue;

            var role = Fold(Text(cells[0].Groups["c"].Value)).Contains("KOORDINATOR", StringComparison.Ordinal)
                ? BolognaInstructorRole.Coordinator
                : BolognaInstructorRole.Instructor;
            var key = name.ToUpper(TrCulture);
            if (byKey.TryGetValue(key, out var existing))
            {
                if (role == BolognaInstructorRole.Coordinator) byKey[key] = existing with { Role = role };
                continue;
            }

            byKey[key] = new BolognaInstructor(name, role);
            order.Add(key);
        }

        return order.Select(k => byKey[k])
            .OrderBy(i => i.Role == BolognaInstructorRole.Coordinator ? 0 : 1)
            .ToList();
    }

    private static string BodyOf(string tableHtml)
    {
        var body = BodyRx().Match(tableHtml);
        return body.Success ? body.Groups["b"].Value : tableHtml;
    }

    /// <summary>Güz → 2n-1, Bahar → 2n. Unknown year or season (or summer) → null.</summary>
    private static int? Semester(int? year, string? season) => (year, season) switch
    {
        (int y and > 0, "GUZ") => 2 * y - 1,
        (int y and > 0, "BAHAR") => 2 * y,
        _ => null
    };

    private static CourseType? ParseType(string text)
    {
        var folded = Fold(text);
        if (folded.Contains("ZORUNLU", StringComparison.Ordinal)) return CourseType.Compulsory;
        if (folded.Contains("SECMELI", StringComparison.Ordinal)) return CourseType.Elective;
        return null;
    }

    /// <summary>Column positions of a course-plan table, read from its header row.</summary>
    private sealed record ListColumns(int Code, int Name, int? Coordinator, int Ects, int Type)
    {
        public int Max => new[] { Code, Name, Coordinator ?? 0, Ects, Type }.Max();

        public static ListColumns? From(string tableHtml)
        {
            var headers = HeaderCellRx().Matches(tableHtml).Select(h => Fold(Text(h.Groups["c"].Value))).ToList();
            int Find(string name) => headers.FindIndex(h => h == name);
            var code = Find("KOD");
            var name = Find("DERS ADI");
            var ects = Find("AKTS");
            var type = Find("TIP");
            if (code < 0 || name < 0 || ects < 0 || type < 0) return null;
            var coordinator = Find("KOORDINATOR");
            return new ListColumns(code, name, coordinator < 0 ? null : coordinator, ects, type);
        }
    }

    internal static string Text(string html)
    {
        var decoded = WebUtility.HtmlDecode(TagRx().Replace(html, " "));
        return WhitespaceRx().Replace(decoded, " ").Trim();
    }

    /// <summary>Upper-case ASCII fold for header/keyword matching only.</summary>
    internal static string Fold(string text) =>
        text.ToUpper(TrCulture)
            .Replace('İ', 'I').Replace('Ğ', 'G').Replace('Ü', 'U').Replace('Ş', 'S').Replace('Ö', 'O').Replace('Ç', 'C');
}
