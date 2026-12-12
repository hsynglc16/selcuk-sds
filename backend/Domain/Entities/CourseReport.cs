namespace SelcukSDS.Api.Domain.Entities;

public enum ReportStatus
{
    /// <summary>Öğretim elemanı hazırlıyor; bölüm başkanlığı göremez.</summary>
    Draft,

    /// <summary>"Bölüm Başkanlığına Gönder" yapıldı; bölüm başkanlığı ve dekanlık görebilir.</summary>
    Submitted,

    /// <summary>Bölüm başkanı revizyon istedi; rapor yeniden öğretim elemanında.</summary>
    RevisionRequested
}

/// <summary>
/// Hoca geri bildirimi madde 6, 10 ve 11: bir sınavın (ExamId dolu) veya dönem sonunun (ExamId boş) raporu.
/// Genel değerlendirme metni, örnek kağıt sayıları ve gönderim durumu burada tutulur.
/// </summary>
public class CourseReport
{
    public int Id { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;
    public int? ExamId { get; set; }
    public Exam? Exam { get; set; }

    public ReportStatus Status { get; set; } = ReportStatus.Draft;

    /// <summary>Öğretim elemanının nihai genel değerlendirmesi (yapay zekâ taslağından düzenlenmiş veya kendisinin yazdığı).</summary>
    public string? GeneralEvaluation { get; set; }

    /// <summary>Yapay zekânın ürettiği son taslak (öneri; öğretim elemanı kabul etmeden rapora girmez).</summary>
    public string? AiDraftEvaluation { get; set; }
    public string? AiModel { get; set; }
    public DateTime? AiGeneratedAt { get; set; }
    public DateTime? EvaluationUpdatedAt { get; set; }
    public int? EvaluationUpdatedById { get; set; }

    /// <summary>Raporda gösterilecek örnek kağıt sayıları (yüksek / orta / düşük başarı grubu).</summary>
    public int HighSampleCount { get; set; } = 2;
    public int MiddleSampleCount { get; set; } = 2;
    public int LowSampleCount { get; set; } = 2;

    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedById { get; set; }
    public string? SubmissionNote { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedById { get; set; }
    public string? ReviewNote { get; set; }
}
