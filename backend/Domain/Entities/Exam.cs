namespace SelcukSDS.Api.Domain.Entities;

public class Exam
{
    public int Id { get; set; }

    public int OfferingId { get; set; }

    public CourseOffering Offering { get; set; } = null!;

    public ExamType ExamType { get; set; }

    public EvaluationType EvaluationType { get; set; } = EvaluationType.MultipleChoice;

    public decimal MaxScore { get; set; } = 100;

    public int QuestionCount { get; set; } = 25;

    public int BookletCount { get; set; } = 1;

    public bool DistributePointsDynamically { get; set; } = true;

    public bool AllowMultipleCorrectOptions { get; set; }

    /// <summary>Sınav sihirbazındaki aktif adım (1..5).</summary>
    public int CurrentStep { get; set; } = 1;

    public bool IsCompleted { get; set; }

    public ICollection<ExamQuestion> Questions { get; set; } = new List<ExamQuestion>();

    public ICollection<ExamStudent> Students { get; set; } = new List<ExamStudent>();

    public ICollection<OpticalRecord> OpticalRecords { get; set; } = new List<OpticalRecord>();
}
