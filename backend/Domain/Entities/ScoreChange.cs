namespace SelcukSDS.Api.Domain.Entities;

/// <summary>
/// One field change of a student's exam score (yönerge §3 "Not düzenleme", §6).
/// Changes made by one operation share <see cref="ChangeGroupId"/> so they can be reverted together.
/// </summary>
public class ScoreChange
{
    public int Id { get; set; }

    public int ExamId { get; set; }

    public int ExamStudentId { get; set; }

    public ExamStudent ExamStudent { get; set; } = null!;

    public Guid ChangeGroupId { get; set; }

    /// <summary>RawScore, ProjectScore, BonusScore, ManualAdjustment, FinalExamScore or Q{n} (question score).</summary>
    public string Field { get; set; } = string.Empty;

    public decimal? OldValue { get; set; }

    public decimal? NewValue { get; set; }

    public string Reason { get; set; } = string.Empty;

    public int? ChangedByUserId { get; set; }

    public DateTime ChangedAt { get; set; }

    /// <summary>Set when this change reverts an earlier group.</summary>
    public Guid? RevertsGroupId { get; set; }
}
