using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Assessment;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>Hoca geri bildirimi madde 7: grup içi ağırlıklar ve ayrı, sınırlı bonus.</summary>
public class AssessmentGroupTests
{
    private static readonly IReadOnlyList<SelcukSDS.Api.Domain.LetterGradeRange> Ranges = GradingDefaults.LetterGradeRanges;

    // Vize(1) grubu: sınav %70, proje(3) %20, quiz(4) %10 → dönem notuna %40. Final(2) %60. Bütünleme(5) finalin yerine.
    private static List<CalcComponent> Plan(bool withBonus = false)
    {
        var list = new List<CalcComponent>
        {
            new(1, 40, null, null, 70),
            new(2, 60, null),
            new(3, 0, null, 1, 20),
            new(4, 0, null, 1, 10),
            new(5, 0, 2),
        };
        if (withBonus)
        {
            list.Add(new CalcComponent(6, 0, null, IsBonus: true));
        }

        return list;
    }

    private static CalcStudent Student(params (int Id, decimal? Score)[] scores) =>
        new("1", scores.ToDictionary(s => s.Id, s => s.Score));

    [Fact]
    public void Group_score_is_computed_first_then_weighted_into_term()
    {
        // Vize grubu = 50*0.7 + 100*0.2 + 80*0.1 = 35 + 20 + 8 = 63; dönem = 63*0.4 + 70*0.6 = 25.2 + 42 = 67.2
        var r = TermScoreCalculator.Calculate(Plan(), Student((1, 50m), (2, 70m), (3, 100m), (4, 80m)), Ranges);
        Assert.Equal(63m, r.GroupScores[1]);
        Assert.Equal(70m, r.GroupScores[2]);
        Assert.Equal(67.2m, r.TermScore);
    }

    [Fact]
    public void Project_cannot_shift_the_midterm_final_split()
    {
        // Proje 100 bile olsa vize grubunun katkısı en fazla %40'tır.
        var r = TermScoreCalculator.Calculate(Plan(), Student((1, 100m), (2, 0m), (3, 100m), (4, 100m)), Ranges);
        Assert.Equal(40m, r.TermScore);
    }

    [Fact]
    public void Makeup_replaces_final_when_higher()
    {
        var r = TermScoreCalculator.Calculate(Plan(), Student((1, 50m), (2, 30m), (3, 50m), (4, 50m), (5, 80m)), Ranges);
        Assert.Equal(80m, r.GroupScores[2]);
        Assert.Equal(68m, r.TermScore); // 50*0.4 + 80*0.6
    }

    [Fact]
    public void Bonus_is_added_separately_and_capped_by_plan_and_100()
    {
        var plan = Plan(withBonus: true);
        var r = TermScoreCalculator.Calculate(plan, Student((1, 50m), (2, 50m), (3, 50m), (4, 50m), (6, 10m)), Ranges, bonusMaxPoints: 5m);
        Assert.Equal(50m, r.ScoreBeforeBonus);
        Assert.Equal(5m, r.BonusApplied);
        Assert.Equal(55m, r.TermScore);

        var top = TermScoreCalculator.Calculate(plan, Student((1, 98m), (2, 98m), (3, 98m), (4, 98m), (6, 5m)), Ranges, bonusMaxPoints: 5m);
        Assert.Equal(2m, top.BonusApplied);
        Assert.Equal(100m, top.TermScore);
    }

    private static PlanComponentInput C(string name, AssessmentComponentType type, int weight, int? replaces = null, int? parent = null, int group = 0) =>
        new(null, name, type, weight, replaces, parent, group);

    [Fact]
    public void Valid_grouped_plan_passes()
    {
        var errors = AssessmentPlanRules.Validate([
            C("Vize", AssessmentComponentType.Midterm, 40, group: 70),
            C("Final", AssessmentComponentType.Final, 60),
            C("Proje", AssessmentComponentType.Project, 0, parent: 0, group: 20),
            C("Quiz", AssessmentComponentType.Quiz, 0, parent: 0, group: 10),
            C("Bütünleme", AssessmentComponentType.Makeup, 0, replaces: 1),
            C("Bonus", AssessmentComponentType.Bonus, 0),
        ], bonusMaxPoints: 5m);
        Assert.Empty(errors);
    }

    [Fact]
    public void Group_weights_must_sum_to_100()
    {
        var errors = AssessmentPlanRules.Validate([
            C("Vize", AssessmentComponentType.Midterm, 40, group: 70),
            C("Final", AssessmentComponentType.Final, 60),
            C("Proje", AssessmentComponentType.Project, 0, parent: 0, group: 20),
        ]);
        Assert.Contains(errors, e => e.Contains("grup içi ağırlıkların toplamı 100"));
    }

    [Fact]
    public void Child_cannot_join_non_exam_group_and_bonus_needs_cap()
    {
        var errors = AssessmentPlanRules.Validate([
            C("Vize", AssessmentComponentType.Midterm, 40),
            C("Final", AssessmentComponentType.Final, 60),
            C("Ödev", AssessmentComponentType.Homework, 0, parent: 3, group: 50),
            C("Proje", AssessmentComponentType.Project, 0, parent: 2, group: 50),
            C("Bonus", AssessmentComponentType.Bonus, 0),
        ], bonusMaxPoints: 0m);
        Assert.Contains(errors, e => e.Contains("yalnızca Ara sınav (Vize) veya Final grubuna"));
        Assert.Contains(errors, e => e.Contains("bonus üst sınırı 0'dan büyük"));
    }
}
