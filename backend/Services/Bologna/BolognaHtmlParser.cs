using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

/// <param name="CoordinatorName">Raw "Koordinatör Adı" cell incl. academic title; null when the column is missing/empty.</param>
public sealed record BolognaListedCourse(
    string Code, string Name, int? Semester, decimal? Ects, CourseType? CourseType, string BolognaCourseId,
    string? CoordinatorName = null);

public sealed record BolognaCourseDetail(int? TheoryHours, int? PracticeHours, IReadOnlyList<string> Outcomes);

/// <summary>Parses bologna.selcuk.edu.tr pages. Pure; never invents data: anything unreadable is null/empty.</summary>
public static partial class BolognaHtmlParser
{
    [GeneratedRegex(@"<table[^>]*>(?<t>[\s\S]*?)</table>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TableRx();
    [GeneratedRegex(@"<tr[^>]*>(?<r>[\s\S]*?)</tr>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex RowRx();
    [GeneratedRegex(@"<td[^>]*>(?<c>[\s\S]*?)</td>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex CellRx();
    [GeneratedRegex(@"D[öo]nem\s*(?<n>\d{1,2})", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SemesterRx();
    [GeneratedRegex(@"<b>\s*(?<v>[^<]+?)\s*</b>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex BoldRx();
    [GeneratedRegex(@"sDgetir\(\s*'(?<id>\d+)'\s*\)", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DetailIdRx();
    [GeneratedRegex(@"<a[^>]*sDgetir[^>]*>(?<n>[\s\S]*?)</a>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex AnchorRx();
    [GeneratedRegex(@"<span[^>]*>\s*(?<t>\d{1,2})\s*/\s*(?<p>\d{1,2})\s*</span>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HoursRx();
    [GeneratedRegex(@"Teorik\s*Saati\s*/\s*Uygulama", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HoursLabelRx();
    [GeneratedRegex(@"<[^>]+>", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TagRx();
    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex WhitespaceRx();
    [GeneratedRegex(@"^D\.?\s*[ÖO]\.?\s*[ÇC]\.?\s*\d+\.?$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OutcomeCodeRx();

    private static readonly CultureInfo TrCulture = new("tr-TR");

    public static IReadOnlyList<BolognaListedCourse> ParseCourseList(string html)
    {
        var result = new List<BolognaListedCourse>();
        if (string.IsNullOrWhiteSpace(html)) return result;

        foreach (Match table in TableRx().Matches(html))
        {
            var tableHtml = table.Groups["t"].Value;
            var semesterMatch = SemesterRx().Match(Text(tableHtml.Split("</thead>", 2)[0]));
            int? semester = semesterMatch.Success ? int.Parse(semesterMatch.Groups["n"].Value, CultureInfo.InvariantCulture) : null;

            foreach (Match row in RowRx().Matches(tableHtml))
            {
                var rowHtml = row.Groups["r"].Value;
                var id = DetailIdRx().Match(rowHtml);
                var cells = CellRx().Matches(rowHtml);
                if (!id.Success || cells.Count < 4) continue;

                var code = Text(cells[0].Groups["c"].Value).Replace(" ", string.Empty).ToUpperInvariant();
                var anchor = AnchorRx().Match(cells[1].Groups["c"].Value);
                var name = Text(anchor.Success ? anchor.Groups["n"].Value : cells[1].Groups["c"].Value);
                if (code.Length < 4 || name.Length == 0) continue;

                var ectsBold = BoldRx().Match(cells[2].Groups["c"].Value);
                decimal? ects = decimal.TryParse(
                    Text(ectsBold.Success ? ectsBold.Groups["v"].Value : cells[2].Groups["c"].Value).Replace(',', '.'),
                    NumberStyles.Number, CultureInfo.InvariantCulture, out var e) ? e : null;

                var coordinator = cells.Count >= 5 ? Text(cells[4].Groups["c"].Value) : string.Empty;
                result.Add(new BolognaListedCourse(code, name, semester, ects, ParseType(Text(cells[3].Groups["c"].Value)), id.Groups["id"].Value,
                    coordinator.Length == 0 ? null : coordinator));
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

        var outcomes = new List<string>();
        foreach (Match table in TableRx().Matches(html))
        {
            var tableHtml = table.Groups["t"].Value;
            var head = Fold(Text(tableHtml.Split("</thead>", 2)[0]));
            // Only "DERS ÖĞRENİM ÇIKTILARI"; skip the "... VE PROGRAM ÇIKTILARI İLİŞKİLERİ" matrix.
            if (!head.Contains("DERS OGRENIM CIKTILARI", StringComparison.Ordinal) || head.Contains("PROGRAM", StringComparison.Ordinal))
                continue;

            foreach (Match row in RowRx().Matches(tableHtml))
            {
                var cells = CellRx().Matches(row.Groups["r"].Value);
                if (cells.Count < 2 || !OutcomeCodeRx().IsMatch(Text(cells[0].Groups["c"].Value))) continue;
                var text = Text(cells[1].Groups["c"].Value);
                if (text.Length > 0) outcomes.Add(text);
            }

            break;
        }

        return new BolognaCourseDetail(theory, practice, outcomes);
    }

    private static CourseType? ParseType(string text)
    {
        var folded = Fold(text);
        if (folded.Contains("ZORUNLU", StringComparison.Ordinal)) return CourseType.Compulsory;
        if (folded.Contains("SECMELI", StringComparison.Ordinal)) return CourseType.Elective;
        return null;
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
