namespace SelcukSDS.Api.Domain.Entities;

public class ExamStudent
{
    public int Id { get; set; }

    public int ExamId { get; set; }

    public Exam Exam { get; set; } = null!;

    public string StudentNumber { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    /// <summary>Optik/cevap anahtarından hesaplanan ham puan (henüz hesaplanmadıysa null).</summary>
    public decimal? RawScore { get; set; }

    public decimal ProjectScore { get; set; }

    public decimal BonusScore { get; set; }

    public decimal ManualAdjustment { get; set; }

    /// <summary>Ham + proje + bonus + manuel düzeltme sonrası nihai sınav puanı.</summary>
    public decimal? FinalExamScore { get; set; }

    public ICollection<OpticalRecord> OpticalRecords { get; set; } = new List<OpticalRecord>();
}
