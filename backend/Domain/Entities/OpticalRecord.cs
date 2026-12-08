namespace SelcukSDS.Api.Domain.Entities;

public class OpticalRecord
{
    public int Id { get; set; }

    public int ExamId { get; set; }

    public Exam Exam { get; set; } = null!;

    public string RawLine { get; set; } = string.Empty;

    public string ParsedStudentNumber { get; set; } = string.Empty;

    public string ParsedName { get; set; } = string.Empty;

    public string ParsedExamType { get; set; } = string.Empty;

    public string BookletType { get; set; } = string.Empty;

    public string RawAnswers { get; set; } = string.Empty;

    public int? MatchedExamStudentId { get; set; }

    public ExamStudent? MatchedExamStudent { get; set; }

    public MatchType MatchType { get; set; } = MatchType.Unmatched;
}
