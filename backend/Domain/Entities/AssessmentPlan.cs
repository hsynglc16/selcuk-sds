namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Component type of a course offering's assessment plan.</summary>
public enum AssessmentComponentType
{
    Midterm,
    Final,
    Makeup,
    Project,
    Homework,
    Lab,
    Quiz
}

/// <summary>
/// Per-offering assessment plan. The letter-grade ranges are snapshotted when the plan is created,
/// so later changes to the faculty grading rule never alter an existing (e.g. archived) offering.
/// </summary>
public class AssessmentPlan
{
    public int Id { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;
    public string LetterGradeRangesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public ICollection<AssessmentComponent> Components { get; set; } = new List<AssessmentComponent>();
}

public class AssessmentComponent
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public AssessmentPlan Plan { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public AssessmentComponentType Type { get; set; }
    /// <summary>Percent of the term score. A replacing component (Bütünleme) stores 0 and uses its target's weight.</summary>
    public int Weight { get; set; }
    public int? ReplacesComponentId { get; set; }
    public int OrderNo { get; set; }
    public ICollection<ComponentScore> Scores { get; set; } = new List<ComponentScore>();
}

/// <summary>Directly entered score for a non-exam component (project, homework, lab, quiz). Null score = did not submit.</summary>
public class ComponentScore
{
    public int Id { get; set; }
    public int ComponentId { get; set; }
    public AssessmentComponent Component { get; set; } = null!;
    public string StudentNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public decimal? Score { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
}
