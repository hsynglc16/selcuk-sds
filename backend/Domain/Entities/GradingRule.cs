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

    /// <summary>Sınav başarı eşiği: puanın en az bu yüzdesini alan öğrenci "başarılı" sayılır (varsayılan %50).</summary>
    public int PassThreshold { get; set; } = 50;

    /// <summary>Öğrenme çıktısına ulaşıldı sayılması için gereken başarı oranı (varsayılan %50).</summary>
    public int OutcomeSuccessThreshold { get; set; } = 50;

    /// <summary>Her kayıtta bir artar; değişiklik geçmişi <see cref="GradingRuleHistory"/> tablosundadır.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Bu sürümün yürürlüğe girdiği dönem (başlangıç tarihi). Önceki/kapanmış dönemler etkilenmez.</summary>
    public int? EffectiveFromTermId { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public int? UpdatedById { get; set; }
}

/// <summary>Not politikasının sürüm geçmişi (yönerge §2, §6: merkezi kurallar sürümlenir).</summary>
public class GradingRuleHistory
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string SnapshotJson { get; set; } = "{}";
    public int? EffectiveFromTermId { get; set; }
    public string? EffectiveFromTermLabel { get; set; }
    public int AppliedOfferingCount { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public int? ChangedById { get; set; }
}
