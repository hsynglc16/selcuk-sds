using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class ItemAnalysisTests
{
    private static (decimal, Dictionary<int, decimal>) Student(decimal total, params decimal[] ratios) =>
        (total, ratios.Select((r, i) => (i + 1, r)).ToDictionary(x => x.Item1, x => x.r));

    [Fact]
    public void Computes_difficulty_and_discrimination_with_27_percent_groups()
    {
        // 10 öğrenci: S1'i yalnızca en yüksek 5 kişi doğru yapıyor (iyi ayırt edici), S2'yi herkes doğru yapıyor.
        var matrix = Enumerable.Range(0, 10)
            .Select(i => Student(100 - i * 10, i < 5 ? 1m : 0m, 1m))
            .ToList();

        var stats = ItemAnalysis.Compute(matrix, 2);

        Assert.Equal(0.50m, stats[1].Difficulty);
        Assert.Equal(1.00m, stats[1].Discrimination); // üst 3 kişi 1, alt 3 kişi 0
        Assert.Equal(1.00m, stats[2].Difficulty);
        Assert.Equal(0.00m, stats[2].Discrimination);
        Assert.StartsWith("Orta güçlükte, çok iyi", ItemAnalysis.Quality(stats[1].Difficulty, stats[1].Discrimination));
        Assert.StartsWith("Kolay, ayırt edici değil", ItemAnalysis.Quality(stats[2].Difficulty, stats[2].Discrimination));
    }

    [Fact]
    public void Too_few_students_gives_insufficient_data()
    {
        var matrix = Enumerable.Range(0, 9).Select(i => Student(i, 1m)).ToList();
        var stats = ItemAnalysis.Compute(matrix, 1);
        Assert.Null(stats[1].Difficulty);
        Assert.Equal("Yetersiz veri", ItemAnalysis.Quality(null, null));
    }
}
