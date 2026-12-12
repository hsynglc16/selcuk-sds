namespace SelcukSDS.Api.Services;

/// <summary>
/// Klasik test kuramına göre madde analizi (yönerge §5 "yeterli veri varsa madde güçlük ve ayırt edicilik").
/// Güçlük indeksi p: soruda alınan puanın soru puanına oranının ortalaması (çoktan seçmelide doğru yanıt oranı).
/// Ayırt edicilik D = p(üst %27) − p(alt %27); gruplar sınav puanına göre ayrılır.
/// Değerlendirilen öğrenci sayısı <see cref="MinStudents"/> altındaysa değer hesaplanmaz ("yetersiz veri").
/// </summary>
public static class ItemAnalysis
{
    public const int MinStudents = 10;
    public const decimal GroupFraction = 0.27m;

    public readonly record struct ItemStat(decimal? Difficulty, decimal? Discrimination);

    public static ItemStat[] Compute(IReadOnlyList<(decimal Total, Dictionary<int, decimal> Ratios)> matrix, int questionCount)
    {
        var result = new ItemStat[questionCount + 1];
        if (matrix.Count < MinStudents)
        {
            return result;
        }

        var ordered = matrix.OrderByDescending(m => m.Total).ToList();
        var groupSize = Math.Max(1, (int)Math.Round(ordered.Count * GroupFraction, MidpointRounding.AwayFromZero));
        var upper = ordered.Take(groupSize).ToList();
        var lower = ordered.Skip(ordered.Count - groupSize).ToList();

        for (var q = 1; q <= questionCount; q++)
        {
            var all = matrix.Where(m => m.Ratios.ContainsKey(q)).Select(m => m.Ratios[q]).ToList();
            if (all.Count < MinStudents)
            {
                continue;
            }

            var p = all.Average();
            decimal? d = null;
            var up = upper.Where(m => m.Ratios.ContainsKey(q)).Select(m => m.Ratios[q]).ToList();
            var low = lower.Where(m => m.Ratios.ContainsKey(q)).Select(m => m.Ratios[q]).ToList();
            if (up.Count > 0 && low.Count > 0)
            {
                d = Math.Round(up.Average() - low.Average(), 2, MidpointRounding.AwayFromZero);
            }

            result[q] = new ItemStat(Math.Round(p, 2, MidpointRounding.AwayFromZero), d);
        }

        return result;
    }

    /// <summary>Ebel ölçütlerine göre kısa yorum.</summary>
    public static string? Quality(decimal? difficulty, decimal? discrimination)
    {
        if (difficulty is null) return "Yetersiz veri";
        var level = difficulty switch
        {
            < 0.30m => "Zor",
            > 0.80m => "Kolay",
            _ => "Orta güçlükte"
        };
        if (discrimination is null) return level;
        var disc = discrimination switch
        {
            >= 0.40m => "çok iyi ayırt ediyor",
            >= 0.30m => "iyi ayırt ediyor",
            >= 0.20m => "düzeltilmeli",
            _ => "ayırt edici değil, gözden geçirilmeli"
        };
        return $"{level}, {disc}";
    }
}
