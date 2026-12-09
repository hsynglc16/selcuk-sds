using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Contracts;

// ==================== MÜDEK IMPROVEMENT ACTIONS ====================

public sealed record OutcomeRateDto(string Code, string Description, decimal? SuccessRate, bool Measured);

/// <summary>Outcome success in a term after the measure was decided (the observed effect).</summary>
public sealed record ActionFollowUpDto(int OfferingId, string TermLabel, decimal? SuccessRate, decimal? Change);

public sealed record ImprovementActionDto(
    int Id,
    int OfferingId,
    string TermLabel,
    string? OutcomeCode,
    string Finding,
    string Action,
    decimal? BaselineRate,
    ImprovementActionStatus Status,
    string? EffectNote,
    int? SourceSuggestionId,
    string? CreatedByName,
    DateTime CreatedAt,
    IReadOnlyList<ActionFollowUpDto> FollowUps);

public sealed record ImprovementActionsResponse(
    int OfferingId,
    string CourseCode,
    string CourseName,
    string TermLabel,
    /// <summary>This offering's outcome success over its completed exams (baseline for new measures).</summary>
    IReadOnlyList<OutcomeRateDto> CurrentOutcomeRates,
    IReadOnlyList<ImprovementActionDto> Actions);

public sealed class CreateImprovementActionRequest
{
    [MaxLength(20)]
    public string? OutcomeCode { get; set; }

    [Required, MinLength(3), MaxLength(2000)]
    public string Finding { get; set; } = string.Empty;

    [Required, MinLength(3), MaxLength(2000)]
    public string Action { get; set; } = string.Empty;

    [Range(0, 100)]
    public decimal? BaselineRate { get; set; }

    public int? SourceSuggestionId { get; set; }
}

public sealed class UpdateImprovementActionRequest
{
    [Required, MinLength(3), MaxLength(2000)]
    public string Finding { get; set; } = string.Empty;

    [Required, MinLength(3), MaxLength(2000)]
    public string Action { get; set; } = string.Empty;

    public ImprovementActionStatus Status { get; set; }

    [MaxLength(2000)]
    public string? EffectNote { get; set; }
}

// ==================== QUESTION BANK ====================

public sealed record QuestionUsageDto(
    int ExamId,
    int OfferingId,
    string TermLabel,
    string ExamLabel,
    int QuestionNumber,
    decimal? SuccessRate,
    int ParticipantCount);

public sealed record QuestionBankItemDto(
    int Id,
    string Text,
    string? OptionsText,
    string? CorrectAnswer,
    decimal? Points,
    string? OutcomeCodes,
    DateTime CreatedAt,
    /// <summary>Mean success over all uses with data; null when never used in a scored exam.</summary>
    decimal? AverageSuccessRate,
    IReadOnlyList<QuestionUsageDto> Usages);

public sealed record ExamOptionDto(int ExamId, string Label, int QuestionCount);

public sealed record QuestionBankResponse(
    int CourseId,
    string CourseCode,
    string CourseName,
    /// <summary>Exams of this offering that a bank question can be linked to.</summary>
    IReadOnlyList<ExamOptionDto> OfferingExams,
    IReadOnlyList<QuestionBankItemDto> Items);

public sealed class CreateQuestionBankItemRequest
{
    [Required, MinLength(3), MaxLength(4000)]
    public string Text { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string? OptionsText { get; set; }

    [MaxLength(20)]
    public string? CorrectAnswer { get; set; }

    [Range(0, 1000)]
    public decimal? Points { get; set; }

    [MaxLength(200)]
    public string? OutcomeCodes { get; set; }

    /// <summary>Optional first use: an exam of this offering and the question's number in it.</summary>
    public int? ExamId { get; set; }

    [Range(1, 200)]
    public int? QuestionNumber { get; set; }
}

public sealed class AddQuestionUsageRequest
{
    [Range(1, int.MaxValue)]
    public int ExamId { get; set; }

    [Range(1, 200)]
    public int QuestionNumber { get; set; }
}

// ==================== ERROR LOG ====================

public sealed record ErrorLogDto(
    long Id,
    DateTime OccurredAt,
    string Method,
    string Path,
    int StatusCode,
    string ExceptionType,
    string Message,
    string? TraceId,
    int? UserId);
