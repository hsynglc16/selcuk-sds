using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

/// <summary>One component of the plan as the calculator sees it.</summary>
public sealed record CalcComponent(int Id, int Weight, int? ReplacesComponentId);

/// <summary>A student's score per component id. Null = did not take / not submitted (counts as 0).</summary>
public sealed record CalcStudent(string StudentNumber, IReadOnlyDictionary<int, decimal?> Scores);

public sealed record CalcResult(
    decimal TermScore,
    string LetterGrade,
    string Status,
    IReadOnlyDictionary<int, decimal> EffectiveScores,
    IReadOnlyList<int> ReplacedComponentIds,
    IReadOnlyList<int> AbsentComponentIds);

/// <summary>Weighted term score from an assessment plan (pure; no I/O).</summary>
public static class TermScoreCalculator
{
    public static CalcResult Calculate(
        IReadOnlyList<CalcComponent> components,
        CalcStudent student,
        IReadOnlyList<LetterGradeRange> ranges)
    {
        var effective = new Dictionary<int, decimal>();
        var replaced = new List<int>();
        var absent = new List<int>();

        decimal ScoreOf(int componentId)
        {
            student.Scores.TryGetValue(componentId, out var s);
            return s is > 0m ? s.Value : 0m;
        }

        foreach (var c in components.Where(c => c.ReplacesComponentId is null))
        {
            student.Scores.TryGetValue(c.Id, out var own);
            var value = ScoreOf(c.Id);
            if (own is null or < 0m)
            {
                absent.Add(c.Id);
            }

            // A replacing component (Bütünleme) counts only when it is in the student's favour.
            foreach (var replacer in components.Where(r => r.ReplacesComponentId == c.Id))
            {
                student.Scores.TryGetValue(replacer.Id, out var rs);
                if (rs is >= 0m && rs.Value > value)
                {
                    value = rs.Value;
                    replaced.Add(c.Id);
                    absent.Remove(c.Id);
                }
            }

            effective[c.Id] = value;
        }

        var total = components
            .Where(c => c.ReplacesComponentId is null)
            .Sum(c => effective[c.Id] * c.Weight / 100m);
        total = Math.Clamp(Math.Round(total, 2, MidpointRounding.AwayFromZero), 0m, 100m);

        var letter = ScoringService.ResolveLetterGrade(total, ranges);
        var status = letter switch
        {
            "FF" => "Kaldı",
            "DC" => "Şartlı Geçti",
            _ => "Geçti"
        };

        return new CalcResult(total, letter, status, effective, replaced, absent);
    }
}
