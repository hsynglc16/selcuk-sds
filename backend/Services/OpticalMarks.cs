using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public enum MarkKind
{
    /// <summary>No mark (space) or the answer column is missing.</summary>
    Blank,

    /// <summary>A single readable option A-E.</summary>
    Option,

    /// <summary>Double/multiple or unreadable mark ('*' or any other non A-E character).</summary>
    MultiMark
}

/// <summary>Pure helpers for optical answer cells, answer-key rows and match status.</summary>
public static class OpticalMarks
{
    public const char MultiMarkChar = '*';

    /// <summary>
    /// Classifies the cell of a question: space/missing → Blank, A-E → Option,
    /// '*' or any other character → MultiMark (the reader could not resolve a single choice).
    /// </summary>
    public static (MarkKind Kind, string Option) Classify(string? rawAnswers, int questionNumber)
    {
        if (string.IsNullOrEmpty(rawAnswers) || questionNumber < 1 || questionNumber > rawAnswers.Length)
        {
            return (MarkKind.Blank, string.Empty);
        }

        char ch = char.ToUpperInvariant(rawAnswers[questionNumber - 1]);
        if (char.IsWhiteSpace(ch) || ch == '\0')
        {
            return (MarkKind.Blank, string.Empty);
        }

        return ch is >= 'A' and <= 'E'
            ? (MarkKind.Option, ch.ToString())
            : (MarkKind.MultiMark, string.Empty);
    }

    /// <summary>
    /// Answer-key rows of the optical file carry an all-zero (or empty) student number and no name.
    /// They are never student rows and must not take part in matching.
    /// </summary>
    public static bool IsAnswerKeyRow(string? parsedStudentNumber, string? parsedName)
    {
        var no = (parsedStudentNumber ?? string.Empty).Trim();
        var name = (parsedName ?? string.Empty).Trim();
        // Ad alanında "CEVAP ANAHTARI" yazan satır, numarası boş veya tamamen 0 ise anahtar satırıdır.
        // (Numarası 0 olup gerçek bir ad taşıyan satır, numarasını kodlamayı unutmuş öğrencidir; adıyla eşleştirilir.)
        var zeroOrEmpty = no.Length == 0 || no.All(c => c == '0');
        var upperName = name.ToUpperInvariant().Replace('İ', 'I');
        if (upperName.Contains("CEVAP") || upperName.Contains("ANAHTAR"))
        {
            return zeroOrEmpty;
        }

        return name.Length == 0 && zeroOrEmpty;
    }

    public static bool IsAnswerKeyRow(OpticalRecord r) => IsAnswerKeyRow(r.ParsedStudentNumber, r.ParsedName);

    /// <summary>A record whose answers count for its matched student (pending fuzzy proposals do not).</summary>
    public static bool IsScoringMatch(OpticalRecord r) =>
        r.MatchedExamStudentId.HasValue &&
        r.MatchType is MatchType.Exact or MatchType.Fuzzy or MatchType.Manual;
}
