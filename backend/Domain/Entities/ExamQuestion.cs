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
}
