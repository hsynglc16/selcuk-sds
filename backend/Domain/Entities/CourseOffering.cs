namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Bir katalog dersinin belirli bir dönemdeki açılışı.</summary>
public class CourseOffering
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int TermId { get; set; }
    public AcademicTerm Term { get; set; } = null!;
    /// <summary>Outcome version this offering is pinned to (null when the course has no outcomes yet).</summary>
    public int? LearningOutcomeSetId { get; set; }
    public LearningOutcomeSet? LearningOutcomeSet { get; set; }
    public ICollection<OfferingStaff> Staff { get; set; } = new List<OfferingStaff>();
    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
}
