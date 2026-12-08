namespace SelcukSDS.Api.Domain.Entities;

public class GradingRule
{
    public int Id { get; set; }

    public string SchemeName { get; set; } = string.Empty;

    /// <summary>Vize ağırlığı (yüzde).</summary>
    public int MidtermWeight { get; set; } = 40;

    /// <summary>Final ağırlığı (yüzde).</summary>
    public int FinalWeight { get; set; } = 60;

    /// <summary>Bütünleme ağırlığı (yüzde). Her zaman <see cref="FinalWeight"/> ile eşittir.</summary>
    public int MakeupWeight { get; set; } = 60;

    /// <summary>Harf notu aralıkları (JSON dizi: [{"letter":"AA","min":90,"max":100}, ...]).</summary>
    public string LetterGradeRangesJson { get; set; } = "[]";
}
