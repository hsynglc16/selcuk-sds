using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Contracts;

public sealed record CourseReportDto(
    int Id,
    int OfferingId,
    int? ExamId,
    string Title,
    ReportStatus Status,
    string? GeneralEvaluation,
    string? AiDraftEvaluation,
    string? AiModel,
    DateTime? AiGeneratedAt,
    DateTime? EvaluationUpdatedAt,
    int HighSampleCount,
    int MiddleSampleCount,
    int LowSampleCount,
    DateTime? SubmittedAt,
    string? SubmittedBy,
    string? SubmissionNote,
    DateTime? ReviewedAt,
    string? ReviewedBy,
    string? ReviewNote,
    bool ExamCompleted,
    bool CanEdit,
    bool CanReview,
    bool CanSubmit = false);

public sealed class UpdateCourseReportRequest
{
    [MaxLength(20000)]
    public string? GeneralEvaluation { get; set; }

    [Range(0, 20)] public int HighSampleCount { get; set; } = 2;
    [Range(0, 20)] public int MiddleSampleCount { get; set; } = 2;
    [Range(0, 20)] public int LowSampleCount { get; set; } = 2;
}

public sealed class SubmitCourseReportRequest
{
    [MaxLength(1000)]
    public string? Note { get; set; }
}

public sealed class RequestRevisionRequest
{
    [Required, MaxLength(2000)]
    public string Note { get; set; } = string.Empty;
}

/// <summary>Bölüm başkanlığı/dekanlık için gönderilmiş rapor listesi satırı.</summary>
public sealed record SubmittedReportListItemDto(
    int Id,
    int OfferingId,
    int? ExamId,
    string CourseCode,
    string CourseName,
    string DepartmentName,
    string AcademicYear,
    string Season,
    string Title,
    string Instructors,
    ReportStatus Status,
    DateTime? SubmittedAt,
    DateTime? ReviewedAt,
    string? ReviewNote);
