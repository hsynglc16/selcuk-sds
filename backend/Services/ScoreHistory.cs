using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

/// <summary>Pure helpers that turn before/after score snapshots into <see cref="ScoreChange"/> rows.</summary>
public static class ScoreHistory
{
    public const string RawScore = nameof(ExamStudent.RawScore);
    public const string ProjectScore = nameof(ExamStudent.ProjectScore);
    public const string BonusScore = nameof(ExamStudent.BonusScore);
    public const string ManualAdjustment = nameof(ExamStudent.ManualAdjustment);
    public const string FinalExamScore = nameof(ExamStudent.FinalExamScore);

    public sealed record Snapshot(decimal? Raw, decimal Project, decimal Bonus, decimal Manual, decimal? Final);

    public static Snapshot Take(ExamStudent s) => new(s.RawScore, s.ProjectScore, s.BonusScore, s.ManualAdjustment, s.FinalExamScore);

    public static List<ScoreChange> Diff(
        int examId, ExamStudent student, Snapshot before, Guid groupId, string reason, int? userId, DateTime now,
        Guid? revertsGroupId = null)
    {
        var after = Take(student);
        var rows = new List<ScoreChange>();

        void Add(string field, decimal? oldValue, decimal? newValue)
        {
            if (oldValue == newValue)
            {
                return;
            }

            rows.Add(new ScoreChange
            {
                ExamId = examId,
                ExamStudentId = student.Id,
                ChangeGroupId = groupId,
                Field = field,
                OldValue = oldValue,
                NewValue = newValue,
                Reason = reason.Trim(),
                ChangedByUserId = userId,
                ChangedAt = now,
                RevertsGroupId = revertsGroupId
            });
        }

        Add(RawScore, before.Raw, after.Raw);
        Add(ProjectScore, before.Project, after.Project);
        Add(BonusScore, before.Bonus, after.Bonus);
        Add(ManualAdjustment, before.Manual, after.Manual);
        Add(FinalExamScore, before.Final, after.Final);
        return rows;
    }

    /// <summary>Restores the old values of every component field in the group (question fields are handled by the caller).</summary>
    public static void ApplyOldValues(ExamStudent student, IEnumerable<ScoreChange> group)
    {
        foreach (var c in group)
        {
            switch (c.Field)
            {
                case RawScore: student.RawScore = c.OldValue; break;
                case ProjectScore: student.ProjectScore = c.OldValue ?? 0m; break;
                case BonusScore: student.BonusScore = c.OldValue ?? 0m; break;
                case ManualAdjustment: student.ManualAdjustment = c.OldValue ?? 0m; break;
                case FinalExamScore: student.FinalExamScore = c.OldValue; break;
            }
        }
    }

    public static string Label(string field) => field switch
    {
        RawScore => "Ham puan",
        ProjectScore => "Proje puanı",
        BonusScore => "Bonus",
        ManualAdjustment => "Manuel düzeltme",
        FinalExamScore => "Düzeltilmiş puan",
        _ when field.StartsWith('Q') => $"S{field[1..]} puanı",
        _ => field
    };
}
