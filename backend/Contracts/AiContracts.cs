using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Contracts;

// ==================== ANSWER-KEY PARSING (DRAFT, NOT SAVED) ====================

public sealed record ParsedQuestionOptionsDto(string? A, string? B, string? C, string? D, string? E);

public sealed record ParsedQuestionDto(
    int Number,
    string? Text,
    ParsedQuestionOptionsDto Options,
    /// <summary>"A" or "A,C" (same format as the answer key); null when the document does not state it.</summary>
    string? Answer,
    decimal? Points,
    bool Unreadable,
    string? Note);

public sealed record ParseQuestionFileResponse(
    int ExamId,
    string FileName,
    string Model,
    string? ModelVersion,
    IReadOnlyList<ParsedQuestionDto> Questions,
    /// <summary>Human-readable warnings, e.g. question count differs from the exam's.</summary>
    IReadOnlyList<string> Warnings);

// ==================== QUESTION–OUTCOME MAPPING SUGGESTION ====================

public sealed class SuggestOutcomeMappingRequest
{
    [Required, MinLength(1), MaxLength(200)]
    public List<MappingQuestionInput> Questions { get; set; } = [];
}

public sealed class MappingQuestionInput
{
    [Range(1, 200)]
    public int Number { get; set; }

    [MaxLength(4000)]
    public string? Text { get; set; }
}

public enum OutcomeRelation
{
    Primary,
    Secondary
}

public sealed record SuggestedOutcomeLinkDto(
    int LearningOutcomeId,
    string Code,
    OutcomeRelation Relation,
    /// <summary>Share of the question's points for this outcome, 0–100; the shares of a question sum to 100.</summary>
    decimal Share,
    string Rationale);

public sealed record OutcomeMappingSuggestionDto(int QuestionNumber, IReadOnlyList<SuggestedOutcomeLinkDto> Outcomes);

public sealed record SuggestOutcomeMappingResponse(
    int ExamId,
    string Model,
    string? ModelVersion,
    IReadOnlyList<OutcomeMappingSuggestionDto> Suggestions,
    IReadOnlyList<string> Warnings);

// ==================== IMPROVEMENT SUGGESTIONS ====================

public sealed record ImprovementSuggestionDto(
    int Id,
    int ExamId,
    SuggestionSource Source,
    string Text,
    string? OriginalText,
    int? RelatedQuestionNumber,
    int? RelatedOutcomeId,
    string? RelatedOutcomeCode,
    string? Metric,
    string? RelatedOption,
    decimal? CitedRate,
    SuggestionStatus Status,
    string? InstructorNote,
    string? Model,
    DateTime CreatedAt,
    DateTime? ReviewedAt);

public sealed record GenerateImprovementSuggestionsResponse(
    int ExamId,
    string Model,
    string? ModelVersion,
    int Generated,
    /// <summary>AI suggestions dropped because they cite a non-existent question/outcome or a wrong rate ("tutarsız — elendi").</summary>
    int RejectedInconsistent,
    IReadOnlyList<string> RejectedReasons,
    IReadOnlyList<ImprovementSuggestionDto> Suggestions);

public sealed class EditImprovementSuggestionRequest
{
    [Required, MinLength(3), MaxLength(2000)]
    public string Text { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? InstructorNote { get; set; }
}

public sealed class ReviewImprovementSuggestionRequest
{
    [MaxLength(2000)]
    public string? InstructorNote { get; set; }
}

public sealed class AddInstructorEvaluationRequest
{
    [Required, MinLength(3), MaxLength(2000)]
    public string Text { get; set; } = string.Empty;

    [Range(1, 200)]
    public int? RelatedQuestionNumber { get; set; }

    public int? RelatedOutcomeId { get; set; }

    [MaxLength(2000)]
    public string? InstructorNote { get; set; }
}

// ==================== AI INVOCATION LOG ====================

public sealed record AiInvocationDto(
    long Id,
    DateTime OccurredAt,
    int? UserId,
    string? UserName,
    int? ExamId,
    string Feature,
    string Model,
    string? ModelVersion,
    string PromptSummary,
    string InputSummary,
    bool Succeeded,
    string? ErrorMessage,
    int DurationMs);
