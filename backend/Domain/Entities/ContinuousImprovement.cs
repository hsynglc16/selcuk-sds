namespace SelcukSDS.Api.Domain.Entities;

public enum ImprovementActionStatus
{
    Planned,
    Applied,
    Evaluated
}

/// <summary>
/// MÜDEK continuous-improvement record (yönerge §5): a measure decided for a course in one term and its observed
/// effect in later terms. Kept per course so the history survives new offerings and outcome versions (matched by code).
/// </summary>
public class ImprovementAction
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;

    /// <summary>Offering (course + term) in which the measure was decided.</summary>
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;

    /// <summary>Outcome code, e.g. "ÖÇ2"; codes stay stable across outcome versions. Null = course-wide.</summary>
    public string? OutcomeCode { get; set; }

    public string Finding { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;

    /// <summary>Outcome success (%) when the measure was decided.</summary>
    public decimal? BaselineRate { get; set; }

    public ImprovementActionStatus Status { get; set; } = ImprovementActionStatus.Planned;
    public string? EffectNote { get; set; }

    /// <summary>Improvement suggestion the measure came from, if any.</summary>
    public int? SourceSuggestionId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Question bank entry of a course (yönerge §5): reused questions and their past success.</summary>
public class QuestionBankItem
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public string? OptionsText { get; set; }
    public string? CorrectAnswer { get; set; }
    public decimal? Points { get; set; }
    public string? OutcomeCodes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedById { get; set; }
    public ICollection<QuestionBankUsage> Usages { get; set; } = new List<QuestionBankUsage>();
}

/// <summary>One use of a bank question in an exam; success is computed live from that exam's analysis.</summary>
public class QuestionBankUsage
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public QuestionBankItem Item { get; set; } = null!;
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int QuestionNumber { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Unhandled server error (yönerge §2: Dekanlık monitors "hata kayıtları"). No request body or student data.</summary>
public class ErrorLog
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public string ExceptionType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? TraceId { get; set; }
    public int? UserId { get; set; }
}
