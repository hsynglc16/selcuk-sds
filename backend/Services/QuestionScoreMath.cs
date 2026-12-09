using System.Globalization;
using System.Text.Json;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

/// <summary>Per-question (open-ended) scores stored as JSON on <see cref="ExamStudent.QuestionScoresJson"/>.</summary>
public static class QuestionScoreMath
{
    public static Dictionary<int, decimal> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var raw = JsonSerializer.Deserialize<Dictionary<string, decimal>>(json) ?? [];
        return raw
            .Where(kv => int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            .ToDictionary(kv => int.Parse(kv.Key, CultureInfo.InvariantCulture), kv => kv.Value);
    }

    public static string? Serialize(IReadOnlyDictionary<int, decimal> scores) =>
        scores.Count == 0
            ? null
            : JsonSerializer.Serialize(scores.OrderBy(kv => kv.Key)
                .ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value));

    public static string FieldName(int questionNumber) => $"Q{questionNumber}";

    public static List<ScoreChange> Diff(
        int examId, int studentId, string? beforeJson, string? afterJson, Guid groupId, string reason, int? userId,
        DateTime now, Guid? revertsGroupId)
    {
        var before = Parse(beforeJson);
        var after = Parse(afterJson);
        var rows = new List<ScoreChange>();
        foreach (var q in before.Keys.Union(after.Keys).OrderBy(q => q))
        {
            decimal? oldValue = before.TryGetValue(q, out var o) ? o : null;
            decimal? newValue = after.TryGetValue(q, out var n) ? n : null;
            if (oldValue == newValue)
            {
                continue;
            }

            rows.Add(new ScoreChange
            {
                ExamId = examId,
                ExamStudentId = studentId,
                ChangeGroupId = groupId,
                Field = FieldName(q),
                OldValue = oldValue,
                NewValue = newValue,
                Reason = reason.Trim(),
                ChangedByUserId = userId,
                ChangedAt = now,
                RevertsGroupId = revertsGroupId
            });
        }

        return rows;
    }

    /// <summary>Restores question scores of a change group to their old values.</summary>
    public static void RevertInto(ExamStudent student, IEnumerable<ScoreChange> group)
    {
        var questionChanges = group.Where(c => c.Field.Length > 1 && c.Field[0] == 'Q' && int.TryParse(c.Field[1..], out _)).ToList();
        if (questionChanges.Count == 0)
        {
            return;
        }

        var scores = Parse(student.QuestionScoresJson);
        foreach (var c in questionChanges)
        {
            var q = int.Parse(c.Field[1..], CultureInfo.InvariantCulture);
            if (c.OldValue.HasValue)
            {
                scores[q] = c.OldValue.Value;
            }
            else
            {
                scores.Remove(q);
            }
        }

        student.QuestionScoresJson = Serialize(scores);
    }
}
