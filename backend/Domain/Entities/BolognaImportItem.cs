namespace SelcukSDS.Api.Domain.Entities;

public class BolognaImportItem
{
    public int Id { get; set; }
    public int BatchId { get; set; }
    public BolognaImportBatch Batch { get; set; } = null!;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseName { get; set; } = string.Empty;
    public int? Semester { get; set; }
    public decimal? Ects { get; set; }
    public CourseType? CourseType { get; set; }
    public int? TheoryHours { get; set; }
    public int? PracticeHours { get; set; }
    public string? BolognaCourseId { get; set; }
    /// <summary>JSON string array of outcome texts read from Bologna.</summary>
    public string OutcomesJson { get; set; } = "[]";
    public int? MatchedCourseId { get; set; }
    public ImportChangeKind ChangeKind { get; set; }
    public bool OutcomesChanged { get; set; }
    public ImportDetailStatus DetailStatus { get; set; } = ImportDetailStatus.Pending;
    public string? Error { get; set; }
    public string? Warning { get; set; }
    /// <summary>True for duplicate-code rows: they can never be approved.</summary>
    public bool IsBlocked { get; set; }
    public ImportDecision Decision { get; set; } = ImportDecision.Pending;
}
