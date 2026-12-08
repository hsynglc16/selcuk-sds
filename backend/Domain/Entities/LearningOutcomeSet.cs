namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Append-only version of a course's learning outcomes (spec A.5). Never updated after creation.</summary>
public class LearningOutcomeSet
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int VersionNo { get; set; }
    public OutcomeSetSource Source { get; set; }
    public int? ImportBatchId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public ICollection<LearningOutcome> Outcomes { get; set; } = new List<LearningOutcome>();
}
