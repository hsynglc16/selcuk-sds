using System.Globalization;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>Catalog course as the diff sees it. Hours are null until known.</summary>
public sealed record CatalogSnapshot(
    int CourseId, string CourseCode, string CourseName, int? Semester, decimal? Ects, CourseType? CourseType,
    int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog);

public sealed record ListMatchItem(BolognaListedCourse Listed, CatalogSnapshot? Match, ImportChangeKind Kind, bool IsBlocked, string? Warning);

public sealed record ListMatchResult(IReadOnlyList<ListMatchItem> Items, IReadOnlyList<CatalogSnapshot> Removed);

public static class BolognaDiff
{
    private static readonly CultureInfo Tr = new("tr-TR");

    public static string NormalizeCode(string code) =>
        new string(code.Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray()).ToUpperInvariant();

    public static string NormalizeText(string text) => Regex.Replace(text.Trim(), @"\s+", " ").ToUpper(Tr);

    public static bool SameText(string a, string b) => NormalizeText(a) == NormalizeText(b);

    public static bool SameOutcomes(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == b.Count && a.Zip(b).All(p => SameText(p.First, p.Second));

    public static ListMatchResult MatchList(IReadOnlyList<BolognaListedCourse> listed, IReadOnlyList<CatalogSnapshot> catalog)
    {
        var catalogGroups = catalog.GroupBy(c => NormalizeCode(c.CourseCode)).ToList();
        var catalogByCode = catalogGroups.Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        var ambiguousCatalogCodes = catalogGroups.Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var duplicateCodes = listed.GroupBy(l => NormalizeCode(l.Code)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();

        var items = listed.Select(l =>
        {
            var code = NormalizeCode(l.Code);
            var normalized = l with { Code = code };
            if (duplicateCodes.Contains(code))
            {
                return new ListMatchItem(normalized, null, ImportChangeKind.New, true, "Bologna listesinde bu kod birden fazla kez geçiyor; eşleştirilmedi.");
            }

            if (ambiguousCatalogCodes.Contains(code))
            {
                return new ListMatchItem(normalized, null, ImportChangeKind.New, true, "Katalogda bu kod birden fazla derse karşılık geliyor; önce katalogu düzeltin.");
            }

            catalogByCode.TryGetValue(code, out var match);
            return new ListMatchItem(normalized, match, Classify(normalized, match, match?.TheoryHours, match?.PracticeHours, false), false, null);
        }).ToList();

        var listedCodes = listed.Select(l => NormalizeCode(l.Code)).ToHashSet();
        var removed = catalog.Where(c => c.IsActiveInCatalog
            && !ambiguousCatalogCodes.Contains(NormalizeCode(c.CourseCode))
            && !listedCodes.Contains(NormalizeCode(c.CourseCode))).ToList();
        return new ListMatchResult(items, removed);
    }

    /// <summary>
    /// Final classification once detail data (hours, outcome change) is known.
    /// Null incoming hours mean "unknown" and are never treated as a change.
    /// </summary>
    public static ImportChangeKind Classify(
        BolognaListedCourse listed, CatalogSnapshot? match, int? theoryHours, int? practiceHours, bool outcomesChanged)
    {
        if (match is null) return ImportChangeKind.New;

        var changed =
            !match.IsActiveInCatalog ||
            !SameText(listed.Name, match.CourseName) ||
            listed.Semester != match.Semester ||
            listed.Ects != match.Ects ||
            listed.CourseType != match.CourseType ||
            (theoryHours is not null && theoryHours != match.TheoryHours) ||
            (practiceHours is not null && practiceHours != match.PracticeHours) ||
            outcomesChanged;

        return changed ? ImportChangeKind.Changed : ImportChangeKind.Unchanged;
    }
}
