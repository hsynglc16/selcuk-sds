using System.Net;
using System.Text.RegularExpressions;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>Department head as published on a program's "Hakkında" page.</summary>
public sealed record BolognaDepartmentHead(string FullName, string? Title, string? Email);

/// <summary>
/// Reads a "Bölüm Başkanı: Prof. Dr. Ad SOYAD" line (and an e-mail just below it) from a program's "Hakkında" page.
/// bolognayeni.selcuk.edu.tr does not publish the head today, so this returns null there and the System Admin enters the
/// head by hand; the lookup starts working without code changes if the site adds the line.
/// </summary>
public static partial class BolognaDepartmentHeadParser
{
    [GeneratedRegex(@"<(script|style)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ScriptRx();
    [GeneratedRegex(@"<[^>]+>", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TagRx();
    [GeneratedRegex(@"^(?:Bölüm|BÖLÜM|Program|PROGRAM)\s+(?:Başkanı|BAŞKANI)(?!\s*(?:Yard|YARD))\s*:?\s*(?<rest>.*)$",
        RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LabelRx();
    [GeneratedRegex(@"^(?<t>(?:(?:Prof\.|Doç\.|Dr\.|Öğr\.\s*Üyesi|Öğr\.\s*Gör\.|Arş\.\s*Gör\.)\s*)*)(?<n>\p{L}[\p{L}'’\-]*(?:\s+\p{L}[\p{L}'’\-]*){1,4})$",
        RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NameRx();
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailRx();

    /// <summary>Lines after the label searched for the head's e-mail.</summary>
    private const int EmailWindow = 4;

    public static BolognaDepartmentHead? Parse(string html)
    {
        var lines = WebUtility.HtmlDecode(TagRx().Replace(ScriptRx().Replace(html, " "), "\n"))
            .Split('\n')
            .Select(l => Regex.Replace(l, @"\s+", " ").Trim())
            .Where(l => l.Length > 0)
            .ToList();

        for (var i = 0; i < lines.Count; i++)
        {
            var label = LabelRx().Match(lines[i]);
            if (!label.Success) continue;

            var nameLine = label.Groups["rest"].Value.Trim();
            var nameIndex = i;
            if (nameLine.Length == 0 && i + 1 < lines.Count)
            {
                nameIndex = i + 1;
                nameLine = lines[nameIndex];
            }

            var name = NameRx().Match(nameLine);
            if (!name.Success) continue;

            var email = lines.Skip(nameIndex).Take(EmailWindow + 1)
                .Select(l => EmailRx().Match(l))
                .FirstOrDefault(m => m.Success)?.Value.ToLowerInvariant();
            var title = name.Groups["t"].Value.Trim();
            return new BolognaDepartmentHead(name.Groups["n"].Value.Trim(), title.Length == 0 ? null : title, email);
        }

        return null;
    }
}
