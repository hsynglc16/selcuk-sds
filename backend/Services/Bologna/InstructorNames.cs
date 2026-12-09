using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>Bologna coordinator name parsed into an academic title and a plain person name.</summary>
public sealed record InstructorName(string? Title, string FullName);

/// <summary>Pure helpers for Bologna coordinator names and term/semester parity. No I/O.</summary>
public static partial class InstructorNames
{
    private static readonly CultureInfo Tr = new("tr-TR");

    // Matched against the tr-TR upper-cased name, longest titles first; applied repeatedly
    // so stacked titles like "ARŞ.GÖR.DR." or "ÖĞR.GÖR.DR." are removed one by one.
    [GeneratedRegex(
        @"^(?:YRD\.?\s*DOÇ\.?\s*DR\.?|PROF\.?\s*DR\.?|DOÇ\.?\s*DR\.?|DR\.?\s*ÖĞR(?:ETİM)?\.?\s*ÜYES[İI]\.?|" +
        @"ÖĞR(?:ETİM)?\.?\s*GÖR(?:EVLİSİ)?\.?|ARŞ(?:TIRMA)?\.?\s*GÖR(?:EVLİSİ)?\.?|UZM\.|OKUTMAN(?=\s)|PROF\.|DOÇ\.|DR\.|DR(?=\s))\s*",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LeadingTitleRx();

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WhitespaceRx();

    /// <summary>Splits "DR. ÖĞRETİM ÜYESİ SEMA  SERVİ" into ("Dr. Öğretim Üyesi", "Sema Servi").</summary>
    public static InstructorName? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var upper = WhitespaceRx().Replace(raw.Trim(), " ").ToUpper(Tr);

        var titles = new List<string>();
        while (true)
        {
            var match = LeadingTitleRx().Match(upper);
            if (!match.Success || match.Length == 0) break;
            titles.Add(match.Value.Trim());
            upper = upper[match.Length..];
        }

        var name = upper.Trim();
        if (name.Length == 0) return null;
        return new InstructorName(titles.Count == 0 ? null : TitleCase(string.Join(" ", titles)), TitleCase(name));
    }

    /// <summary>Key used to compare a coordinator with a user's FullName (titles stripped, tr-TR upper case).</summary>
    public static string MatchKey(string fullName)
    {
        var parsed = Parse(fullName);
        return parsed is null ? string.Empty : parsed.FullName.ToUpper(Tr);
    }

    /// <summary>"SEMA SERVİ" → "Sema Servi", "PROF.DR." → "Prof.Dr." using Turkish casing rules (I→ı, İ→i).</summary>
    public static string TitleCase(string text)
    {
        var lower = WhitespaceRx().Replace(text.Trim(), " ").ToLower(Tr);
        var sb = new StringBuilder(lower.Length);
        for (var i = 0; i < lower.Length; i++)
        {
            var startOfWord = i == 0 || !char.IsLetter(lower[i - 1]);
            sb.Append(startOfWord ? char.ToUpper(lower[i], Tr) : lower[i]);
        }

        return sb.ToString();
    }

    /// <summary>"Esma Eryılmaz Doğan" → "esma.eryilmaz.dogan" (ASCII only).</summary>
    public static string EmailLocalPart(string fullName)
    {
        var folded = fullName.ToLower(Tr)
            .Replace('ç', 'c').Replace('ğ', 'g').Replace('ı', 'i').Replace('ö', 'o').Replace('ş', 's').Replace('ü', 'u')
            .Replace('â', 'a').Replace('î', 'i').Replace('û', 'u');
        var parts = folded.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => new string(p.Where(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray()))
            .Where(p => p.Length > 0);
        var local = string.Join(".", parts);
        return local.Length == 0 ? "ogretim.elemani" : local;
    }

    /// <summary>Güz → odd semesters, Bahar → even, Yaz → all. A course without a semester (elective pool) always matches.</summary>
    public static bool MatchesSeason(int? semester, TermSeason season) => semester is not int s || season switch
    {
        TermSeason.Fall => s % 2 == 1,
        TermSeason.Spring => s % 2 == 0,
        _ => true
    };

    /// <summary>Sınıf = ceil(yarıyıl / 2).</summary>
    public static int? ClassYear(int? semester) => semester is int s and > 0 ? (s + 1) / 2 : null;
}
