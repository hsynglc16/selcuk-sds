namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Exam-specific question numbers for one outcome. Interim until QuestionOutcomeLink (sub-project 4).</summary>
public class ExamOutcomeMapping
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int LearningOutcomeId { get; set; }
    public LearningOutcome LearningOutcome { get; set; } = null!;
    public string MappedQuestionNumbersJson { get; set; } = "[]";
}
