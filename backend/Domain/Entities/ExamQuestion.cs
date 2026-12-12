namespace SelcukSDS.Api.Domain.Entities;

public class ExamQuestion
{
    public int Id { get; set; }

    public int ExamId { get; set; }

    public Exam Exam { get; set; } = null!;

    /// <summary>"A", "B", ...</summary>
    public string BookletType { get; set; } = "A";

    /// <summary>1..N</summary>
    public int QuestionNumber { get; set; }

    public decimal PointValue { get; set; }

    /// <summary>Doğru şık(lar): "A" veya "A,B".</summary>
    public string CorrectOptions { get; set; } = string.Empty;

    /// <summary>İptal soru: everyone receives full points; excluded from item and outcome analysis.</summary>
    public bool IsCancelled { get; set; }

    /// <summary>Karma sınavda açık uçlu (klasik) soru: puan, öğrenci listesindeki "Soru N" sütunundan gelir.</summary>
    public bool IsOpenEnded { get; set; }

    /// <summary>
    /// Kitapçıklar arası eşleştirme: bu sorunun A kitapçığındaki karşılığının numarası. A kitapçığında kendi numarasıdır.
    /// Null ise sıra aynı kabul edilir. Soru bazlı analiz ve öğrenme çıktısı raporları bu numaraya göre birleştirilir.
    /// </summary>
    public int? CanonicalQuestionNumber { get; set; }

    /// <summary>
    /// Seçenek eşleştirmesi: bu kitapçıktaki A..E seçeneklerinin A kitapçığındaki karşılıkları (5 harf, ör. "CABED":
    /// bu kitapçığın A şıkkı = A kitapçığının C şıkkı). Null ise seçenek sırası aynıdır.
    /// </summary>
    public string? OptionMap { get; set; }
}
