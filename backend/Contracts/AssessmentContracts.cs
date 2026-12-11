using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Contracts;

public sealed record AssessmentComponentDto(
    int Id,
    string Name,
    AssessmentComponentType Type,
    int Weight,
    int? ReplacesComponentId,
    int OrderNo,
    bool IsExamBacked,
    int? ExamId,
    bool ExamCompleted,
    bool HasScores,
    int? ParentComponentId = null,
    int GroupWeight = 0);

public sealed record LetterRangeDto(string Letter, int Min, int Max);

public sealed record AssessmentPlanDto(
    int OfferingId,
    IReadOnlyList<AssessmentComponentDto> Components,
    IReadOnlyList<LetterRangeDto> LetterGradeRanges,
    DateTime UpdatedAt,
    decimal BonusMaxPoints = 0m);

public sealed record SaveAssessmentComponentRequest(
    int? Id,
    [Required, MaxLength(60)] string Name,
    AssessmentComponentType Type,
    [Range(0, 100)] int Weight,
    int? ReplacesIndex,
    int? ParentIndex = null,
    [Range(0, 100)] int GroupWeight = 0);

public sealed record SaveAssessmentPlanRequest(
    [Required] List<SaveAssessmentComponentRequest> Components,
    [Range(0, 20)] decimal? BonusMaxPoints = null);

public sealed record DirectScoreRowDto(string StudentNumber, string FullName, decimal? Score);

public sealed record DirectScoresDto(int ComponentId, string ComponentName, IReadOnlyList<DirectScoreRowDto> Rows);

public sealed record SaveDirectScoreRow(
    [Required, MaxLength(20)] string StudentNumber,
    [MaxLength(200)] string? FullName,
    [Range(0, 100)] decimal? Score);

public sealed record SaveDirectScoresRequest([Required] List<SaveDirectScoreRow> Rows, [MaxLength(500)] string? Reason);

public sealed record TermComponentColumnDto(
    int Id,
    string Name,
    AssessmentComponentType Type,
    int Weight,
    int? ReplacesComponentId,
    bool IsComplete,
    int? ParentComponentId = null,
    int GroupWeight = 0);

public sealed record PlanTermStudentDto(
    string StudentNumber,
    string FullName,
    IReadOnlyDictionary<int, decimal?> ComponentScores,
    IReadOnlyList<int> AbsentComponentIds,
    IReadOnlyList<int> ReplacedComponentIds,
    decimal TermScore,
    string LetterGrade,
    string Status,
    IReadOnlyDictionary<int, decimal>? GroupScores = null,
    decimal BonusApplied = 0m);

public sealed record PreviousTermSummaryDto(
    int OfferingId,
    string AcademicYear,
    string Season,
    int StudentCount,
    decimal ClassAverage,
    decimal PassRate,
    int? OutcomeSetVersionNo,
    bool OutcomeSetDiffers);

public sealed record PlanTermEvaluationResponse(
    int OfferingId,
    string CourseCode,
    string CourseName,
    string AcademicYear,
    string Season,
    int? OutcomeSetVersionNo,
    IReadOnlyList<TermComponentColumnDto> Components,
    IReadOnlyList<string> MissingComponents,
    int TotalStudents,
    decimal ClassAverage,
    decimal PassRate,
    IReadOnlyList<LetterGradeDistributionDto> LetterGradeDistribution,
    IReadOnlyList<PlanTermStudentDto> Students,
    IReadOnlyList<PreviousTermSummaryDto> PreviousTerms,
    decimal BonusMaxPoints = 0m);
