using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services;

public static class GradingRuleValidator
{
    /// <summary>
    /// Vize + Final toplamının 100 olmasını ve harf notu aralıklarının
    /// AA→FF sırasıyla 0-100 aralığını boşluksuz/çakışmasız kapsamasını doğrular.
    /// </summary>
    public static IReadOnlyList<string> Validate(int midtermWeight, int finalWeight, IReadOnlyList<LetterGradeRange> ranges)
    {
        var errors = new List<string>();

        if (midtermWeight is < 0 or > 100 || finalWeight is < 0 or > 100)
        {
            errors.Add("Ağırlıklar 0 ile 100 arasında olmalıdır.");
        }

        if (midtermWeight + finalWeight != 100)
        {
            errors.Add($"Vize (%{midtermWeight}) + Final (%{finalWeight}) toplamı %100 olmalıdır (şu an %{midtermWeight + finalWeight}).");
        }

        errors.AddRange(ValidateLetterRanges(ranges));
        return errors;
    }

    public static IReadOnlyList<string> ValidateLetterRanges(IReadOnlyList<LetterGradeRange> ranges)
    {
        var errors = new List<string>();
        var expected = GradingDefaults.LetterOrder;

        var normalized = ranges
            .Select(r => r with { Letter = (r.Letter ?? string.Empty).Trim().ToUpperInvariant() })
            .ToList();

        var duplicates = normalized.GroupBy(r => r.Letter).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
        {
            errors.Add($"Tekrarlanan harf notları: {string.Join(", ", duplicates)}.");
        }

        var missing = expected.Except(normalized.Select(r => r.Letter)).ToList();
        if (missing.Count > 0)
        {
            errors.Add($"Eksik harf notları: {string.Join(", ", missing)}.");
        }

        var unknown = normalized.Select(r => r.Letter).Except(expected).ToList();
        if (unknown.Count > 0)
        {
            errors.Add($"Geçersiz harf notları: {string.Join(", ", unknown)}.");
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var ordered = expected.Select(letter => normalized.Single(r => r.Letter == letter)).ToList();

        foreach (var range in ordered.Where(r => r.Min > r.Max))
        {
            errors.Add($"{range.Letter}: alt sınır ({range.Min}) üst sınırdan ({range.Max}) büyük olamaz.");
        }

        if (ordered[0].Max != 100)
        {
            errors.Add($"AA üst sınırı 100 olmalıdır (şu an {ordered[0].Max}).");
        }

        if (ordered[^1].Min != 0)
        {
            errors.Add($"FF alt sınırı 0 olmalıdır (şu an {ordered[^1].Min}).");
        }

        for (var i = 1; i < ordered.Count; i++)
        {
            var upper = ordered[i - 1];
            var lower = ordered[i];
            if (lower.Max != upper.Min - 1)
            {
                errors.Add($"{lower.Letter} üst sınırı ({lower.Max}), {upper.Letter} alt sınırının bir eksiği ({upper.Min - 1}) olmalıdır.");
            }
        }

        return errors;
    }
}
