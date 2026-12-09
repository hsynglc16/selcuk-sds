using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Assessment;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;
using Xunit;

namespace SelcukSDS.Tests;

public class AssessmentPlanTests
{
    private static PlanComponentInput C(string name, AssessmentComponentType type, int weight, int? replaces = null) =>
        new(null, name, type, weight, replaces);

    [Fact]
    public void Plan_weights_must_total_100_excluding_the_makeup()
    {
        var ok = AssessmentPlanRules.Validate([
            C("Vize", AssessmentComponentType.Midterm, 30),
            C("Quiz 1", AssessmentComponentType.Quiz, 10),
            C("Quiz 2", AssessmentComponentType.Quiz, 10),
            C("Final", AssessmentComponentType.Final, 50),
            C("Bütünleme", AssessmentComponentType.Makeup, 0, 3)
        ]);
        Assert.Empty(ok);

        var bad = AssessmentPlanRules.Validate([C("Vize", AssessmentComponentType.Midterm, 40), C("Final", AssessmentComponentType.Final, 50)]);
        Assert.Contains(bad, e => e.Contains("100"));
    }

    [Fact]
    public void Makeup_may_only_replace_a_final_and_names_are_unique()
    {
        var errors = AssessmentPlanRules.Validate([
            C("Vize", AssessmentComponentType.Midterm, 40),
            C("vize", AssessmentComponentType.Project, 60),
            C("Bütünleme", AssessmentComponentType.Makeup, 0, 0)
        ]);
        Assert.Contains(errors, e => e.Contains("final"));
        Assert.Contains(errors, e => e.Contains("birden fazla"));
    }

    [Fact]
    public void Calculator_uses_weights_takes_the_better_of_final_and_makeup_and_counts_absence_as_zero()
    {
        var comps = new List<CalcComponent> { new(1, 40, null), new(2, 60, null), new(3, 0, 2) };
        var ranges = GradingDefaults.LetterGradeRanges;

        var makeup = TermScoreCalculator.Calculate(comps,
            new CalcStudent("1", new Dictionary<int, decimal?> { [1] = 50, [2] = 30, [3] = 80 }), ranges);
        Assert.Equal(68m, makeup.TermScore); // 0.4*50 + 0.6*80
        Assert.Contains(2, makeup.ReplacedComponentIds);

        var absent = TermScoreCalculator.Calculate(comps,
            new CalcStudent("2", new Dictionary<int, decimal?> { [1] = null, [2] = 70 }), ranges);
        Assert.Equal(42m, absent.TermScore);
        Assert.Contains(1, absent.AbsentComponentIds);
        Assert.Equal("FF", absent.LetterGrade);
    }

    private static (AssessmentPlanService Plans, TermEvaluationService Eval) Services(OrgFixture f)
    {
        var user = new FakeCurrentUser(f.ResponsibleId);
        var plans = new AssessmentPlanService(f.Db, user, new AuditLogger(f.Db, user));
        return (plans, new TermEvaluationService(f.Db, plans));
    }

    [Fact]
    public async Task Default_plan_comes_from_the_grading_rule_and_snapshots_letter_ranges()
    {
        var f = await OrgFixture.CreateAsync();
        var (plans, _) = Services(f);

        var plan = await plans.GetPlanAsync(f.ActiveOfferingId);

        Assert.Equal(["Vize", "Final", "Bütünleme"], plan.Components.Select(c => c.Name));
        Assert.Equal(100, plan.Components.Where(c => c.ReplacesComponentId is null).Sum(c => c.Weight));
        Assert.NotEmpty(plan.LetterGradeRanges);
    }

    [Fact]
    public async Task Plan_update_adds_project_component_and_direct_scores_drive_the_term_evaluation()
    {
        var f = await OrgFixture.CreateAsync();
        var (plans, eval) = Services(f);
        var plan = await plans.GetPlanAsync(f.ActiveOfferingId);
        var vize = plan.Components.Single(c => c.Name == "Vize");
        var final = plan.Components.Single(c => c.Name == "Final");

        var saved = await plans.UpdatePlanAsync(f.ActiveOfferingId, new SaveAssessmentPlanRequest([
            new(vize.Id, "Vize", AssessmentComponentType.Midterm, 30, null),
            new(null, "Proje", AssessmentComponentType.Project, 20, null),
            new(final.Id, "Final", AssessmentComponentType.Final, 50, null),
            new(null, "Bütünleme", AssessmentComponentType.Makeup, 0, 2)
        ]));
        Assert.True(saved.IsSuccess, saved.Error);
        var proje = saved.Value!.Components.Single(c => c.Name == "Proje");

        // Midterm exam results for one student; project score entered directly.
        var exam = await f.Db.Exams.FirstAsync(e => e.Id == f.ActiveExamId);
        exam.IsCompleted = true;
        f.Db.ExamStudents.Add(new ExamStudent { ExamId = exam.Id, StudentNumber = "245010001", FullName = "Deneme Öğrenci", FinalExamScore = 60, RawScore = 60 });
        await f.Db.SaveChangesAsync();
        var scores = await plans.SaveDirectScoresAsync(f.ActiveOfferingId, proje.Id,
            new SaveDirectScoresRequest([new("245010001", null, 90)], "ilk giriş"));
        Assert.True(scores.IsSuccess, scores.Error);

        var result = await eval.EvaluateAsync(f.ActiveOfferingId);
        Assert.True(result.IsSuccess, result.Error);
        var student = Assert.Single(result.Value!.Students);
        Assert.Equal(36m, student.TermScore); // 0.3*60 + 0.2*90 + 0.5*0 (no final yet)
        Assert.Contains("Final", result.Value.MissingComponents);
        Assert.True(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.AssessmentPlanChanged));
    }

    [Fact]
    public async Task A_component_with_scores_cannot_be_removed()
    {
        var f = await OrgFixture.CreateAsync();
        var (plans, _) = Services(f);
        var plan = await plans.GetPlanAsync(f.ActiveOfferingId);
        f.Db.ExamStudents.Add(new ExamStudent { ExamId = f.ActiveExamId, StudentNumber = "1", FullName = "X", FinalExamScore = 10 });
        await f.Db.SaveChangesAsync();
        var final = plan.Components.Single(c => c.Name == "Final");

        var result = await plans.UpdatePlanAsync(f.ActiveOfferingId, new SaveAssessmentPlanRequest([
            new(null, "Proje", AssessmentComponentType.Project, 40, null),
            new(final.Id, "Final", AssessmentComponentType.Final, 60, null)
        ]));

        Assert.False(result.IsSuccess);
        Assert.Equal(AssessmentPlanService.ComponentHasScores, result.Code);
    }

    [Theory]
    [InlineData(TermStatus.Active, true)]
    [InlineData(TermStatus.Closed, false)]
    public void Head_and_responsible_may_edit_the_plan_only_in_a_writable_term(TermStatus status, bool allowed)
    {
        var head = new AccessProfile(1, false, new HashSet<int> { 7 }, new Dictionary<int, StaffRole>());
        var responsible = new AccessProfile(2, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [3] = StaffRole.Responsible });
        var assistant = new AccessProfile(4, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [3] = StaffRole.Assistant });
        var target = new AccessTarget(7, 3, status);

        Assert.Equal(allowed, AccessRules.IsAllowed(head, Permission.EditAssessmentPlan, target));
        Assert.Equal(allowed, AccessRules.IsAllowed(responsible, Permission.EditAssessmentPlan, target));
        Assert.False(AccessRules.IsAllowed(assistant, Permission.EditAssessmentPlan, target));
    }
}
