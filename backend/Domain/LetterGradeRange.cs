using System.Text.Json;

namespace SelcukSDS.Api.Domain;

/// <summary>Bir harf notunun kapsadığı tam sayı puan aralığı (Min ve Max dahil).</summary>
public sealed record LetterGradeRange(string Letter, int Min, int Max);

public static class GradingDefaults
{
    public const string SchemeName = "AA – BA – BB – CB – CC – DC – FF";
    public const int MidtermWeight = 40;
    public const int FinalWeight = 60;

    /// <summary>Yüksekten düşüğe kanonik harf sırası.</summary>
    public static readonly IReadOnlyList<string> LetterOrder = ["AA", "BA", "BB", "CB", "CC", "DC", "FF"];

    public static readonly IReadOnlyList<LetterGradeRange> LetterGradeRanges =
    [
        new("AA", 90, 100),
        new("BA", 85, 89),
        new("BB", 75, 84),
        new("CB", 70, 74),
        new("CC", 60, 69),
        new("DC", 50, 59),
        new("FF", 0, 49)
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize(IEnumerable<LetterGradeRange> ranges) =>
        JsonSerializer.Serialize(ranges, JsonOptions);

    public static IReadOnlyList<LetterGradeRange> Deserialize(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<LetterGradeRange>>(json, JsonOptions) ?? [];
}
