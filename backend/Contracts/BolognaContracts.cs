using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

public sealed record BolognaImportSummaryDto(
    int Id, int DepartmentId, ImportBatchStatus Status, DateTime StartedAt, string StartedByFullName,
    int TotalItems, int PendingDetails, int FailedDetails);

public sealed record FetchDetailsResultDto(int Fetched, int Failed, int Remaining, ImportBatchStatus Status);

public sealed record CourseFieldsDto(
    string CourseCode, string CourseName, int? Semester, decimal? Ects, CourseType? CourseType,
    int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog);

public sealed record BolognaImportItemDto(
    int Id, ImportChangeKind ChangeKind, ImportDetailStatus DetailStatus, ImportDecision Decision,
    bool IsBlocked, bool OutcomesChanged, string? Error, string? Warning,
    int? MatchedCourseId, CourseFieldsDto? Current, CourseFieldsDto Incoming,
    IReadOnlyList<string> CurrentOutcomes, IReadOnlyList<string> IncomingOutcomes, int? CurrentOutcomeVersionNo);

public sealed record BolognaImportDetailDto(BolognaImportSummaryDto Summary, IReadOnlyList<BolognaImportItemDto> Items);

public sealed class ItemDecisionRequest
{
    [Range(1, int.MaxValue)]
    public int ItemId { get; set; }

    public ImportDecision Decision { get; set; }
}

public sealed record ApplyImportResultDto(int Created, int Updated, int Deactivated, int Rejected, int OutcomeSetsCreated, int DraftOfferingsMoved);

public sealed record LearningOutcomeItemDto(int Id, string Code, int OrderNo, string Description);

public sealed record LearningOutcomeSetDto(
    int Id, int CourseId, int VersionNo, OutcomeSetSource Source, string? Note, DateTime CreatedAt,
    string? CreatedByFullName, IReadOnlyList<LearningOutcomeItemDto> Outcomes);

public sealed class OutcomeInput
{
    [MaxLength(20)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "Öğrenme çıktısı açıklaması zorunludur.")]
    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;
}

public sealed class CreateOutcomeSetRequest
{
    [MinLength(1, ErrorMessage = "En az bir öğrenme çıktısı girilmelidir.")]
    public List<OutcomeInput> Outcomes { get; set; } = [];

    [Required(ErrorMessage = "Sürüm notu zorunludur.")]
    [MaxLength(500)]
    public string Note { get; set; } = string.Empty;
}

public sealed record OfferingOutcomeSetDto(int OfferingId, int? OutcomeSetId, int? VersionNo, int? LatestVersionNo);
