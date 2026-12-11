using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

/// <summary>One component of the plan as the calculator sees it.</summary>
public sealed record CalcComponent(
    int Id, int Weight, int? ReplacesComponentId,
    int? ParentComponentId = null, int GroupWeight = 0, bool IsBonus = false);

/// <summary>A student's score per component id. Null = did not take / not submitted (counts as 0).</summary>
public sealed record CalcStudent(string StudentNumber, IReadOnlyDictionary<int, decimal?> Scores);

public sealed record CalcResult(
    decimal TermScore,
    string LetterGrade,
    string Status,
    IReadOnlyDictionary<int, decimal> EffectiveScores,
    IReadOnlyList<int> ReplacedComponentIds,
    IReadOnlyList<int> AbsentComponentIds)
{
    /// <summary>Score of each top-level component after its group (exam + project/quiz...) is combined, 0–100.</summary>
    public IReadOnlyDictionary<int, decimal> GroupScores { get; init; } = new Dictionary<int, decimal>();

    /// <summary>Bonus points actually added (after the plan's cap and the 100 ceiling).</summary>
    public decimal BonusApplied { get; init; }

    /// <summary>Weighted term score before bonus.</summary>
    public decimal ScoreBeforeBonus { get; init; }
}

/// <summary>Weighted term score from an assessment plan (pure; no I/O).</summary>
public static class TermScoreCalculator
{
    public static CalcResult Calculate(
        IReadOnlyList<CalcComponent> components,
        CalcStudent student,
        IReadOnlyList<LetterGradeRange> ranges,
        decimal bonusMaxPoints = 0m)
    {
        var effective = new Dictionary<int, decimal>();
        var replaced = new List<int>();
        var absent = new List<int>();

        decimal ScoreOf(int componentId)
        {
            student.Scores.TryGetValue(componentId, out var s);
            return s is > 0m ? s.Value : 0m;
        }

        foreach (var c in components.Where(c => c.ReplacesComponentId is null && !c.IsBonus))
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

        // Grup puanı: grup başının (sınav) kendi puanı ve gruba bağlı bileşenler grup içi ağırlıklarıyla birleşir.
        var groupScores = new Dictionary<int, decimal>();
        var topLevel = components.Where(c => c.ReplacesComponentId is null && c.ParentComponentId is null && !c.IsBonus).ToList();
        foreach (var head in topLevel)
        {
            var children = components.Where(x => x.ParentComponentId == head.Id && !x.IsBonus).ToList();
            var groupScore = children.Count == 0
                ? effective[head.Id]
                : effective[head.Id] * head.GroupWeight / 100m
                  + children.Sum(ch => (effective.TryGetValue(ch.Id, out var v) ? v : 0m) * ch.GroupWeight / 100m);
            groupScores[head.Id] = Math.Round(groupScore, 2, MidpointRounding.AwayFromZero);
        }

        var weighted = topLevel.Sum(c => groupScores[c.Id] * c.Weight / 100m);
        weighted = Math.Clamp(Math.Round(weighted, 2, MidpointRounding.AwayFromZero), 0m, 100m);

        // Bonus ayrı bir ek puandır: plan sınırını ve 100'ü aşamaz.
        var bonusApplied = 0m;
        var bonus = components.FirstOrDefault(c => c.IsBonus);
        if (bonus is not null && bonusMaxPoints > 0m)
        {
            var requested = Math.Clamp(ScoreOf(bonus.Id), 0m, bonusMaxPoints);
            bonusApplied = Math.Min(requested, 100m - weighted);
        }

        var total = Math.Round(weighted + bonusApplied, 2, MidpointRounding.AwayFromZero);

        var letter = ScoringService.ResolveLetterGrade(total, ranges);
        var status = letter switch
        {
            "FF" => "Kaldı",
            "DC" => "Şartlı Geçer",
            _ => "Geçti"
        };

        return new CalcResult(total, letter, status, effective, replaced, absent)
        {
            GroupScores = groupScores,
            BonusApplied = bonusApplied,
            ScoreBeforeBonus = weighted
        };
    }
}
