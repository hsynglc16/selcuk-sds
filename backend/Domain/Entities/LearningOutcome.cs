namespace SelcukSDS.Api.Domain.Entities;

public class LearningOutcome
{
    public int Id { get; set; }
    public int LearningOutcomeSetId { get; set; }
    public LearningOutcomeSet Set { get; set; } = null!;
    /// <summary>Örn. "DÖÇ1".</summary>
    public string Code { get; set; } = string.Empty;
    public int OrderNo { get; set; }
    public string Description { get; set; } = string.Empty;
}
