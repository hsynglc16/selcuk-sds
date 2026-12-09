namespace SelcukSDS.Api.Domain.Entities;

public enum SuggestionStatus
{
    Draft,
    Accepted,
    Edited,
    Rejected
}

public enum SuggestionSource
{
    Ai,
    Instructor
}

/// <summary>
/// An improvement suggestion for an exam (yönerge §4). AI suggestions start as Draft and only the instructor
/// accepts, edits or rejects them; the instructor can also add an own evaluation (Source = Instructor).
/// Suggestions never change scores.
/// </summary>
public class ImprovementSuggestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public SuggestionSource Source { get; set; } = SuggestionSource.Ai;

    /// <summary>Current text (the instructor's edit when Status = Edited).</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The text as the AI produced it; kept for traceability after edits.</summary>
    public string? OriginalText { get; set; }

    public int? RelatedQuestionNumber { get; set; }
    public int? RelatedOutcomeId { get; set; }

    /// <summary>Metric the rate refers to: QuestionSuccessRate, WrongOptionRate or OutcomeSuccessRate.</summary>
    public string? Metric { get; set; }

    /// <summary>For WrongOptionRate: the wrong option, e.g. "C".</summary>
    public string? RelatedOption { get; set; }

    /// <summary>The percentage (0–100) the suggestion cites; validated against the computed analysis.</summary>
    public decimal? CitedRate { get; set; }

    public SuggestionStatus Status { get; set; } = SuggestionStatus.Draft;
    public string? InstructorNote { get; set; }

    /// <summary>Model and version that produced it; null for instructor entries.</summary>
    public string? Model { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedById { get; set; }
    public int? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
}
