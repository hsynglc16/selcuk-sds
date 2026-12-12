using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Yönerge §2/§6: merkezi not kuralı sürümlenir, yürürlük dönemiyle uygulanır; kapanmış/arşiv dönemler etkilenmez.</summary>
public class GradingRuleVersioningTests
{
    private static GradingRulesController Controller(OrgFixture f) =>
        new(f.Db, NullLogger<GradingRulesController>.Instance, new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId)), new FakeCurrentUser(f.DeanId));

    private static async Task SeedPlansAsync(OrgFixture f)
    {
        f.Db.GradingRules.Add(new GradingRule
        {
            SchemeName = "Test", MidtermWeight = 40, FinalWeight = 60, MakeupWeight = 60,
            LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges)
        });
        foreach (var id in new[] { f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId })
        {
            f.Db.AssessmentPlans.Add(new AssessmentPlan
            {
                OfferingId = id, LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges),
                PassThreshold = 50, OutcomeSuccessThreshold = 50
            });
        }

        await f.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task New_version_applies_from_effective_term_and_never_touches_closed_or_archived_terms()
    {
        var f = await OrgFixture.CreateAsync();
        await SeedPlansAsync(f);

        var result = await Controller(f).Update(new UpdateGradingRuleRequest
        {
            MidtermWeight = 40, FinalWeight = 60, PassThreshold = 60, OutcomeSuccessThreshold = 70, EffectiveFromTermId = f.ActiveTermId
        }, default);

        var dto = Assert.IsType<GradingRuleDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(2, dto.Version);
        Assert.Equal(60, dto.PassThreshold);

        var plans = await f.Db.AssessmentPlans.AsNoTracking().ToDictionaryAsync(p => p.OfferingId);
        Assert.Equal(60, plans[f.ActiveOfferingId].PassThreshold);
        Assert.Equal(70, plans[f.ActiveOfferingId].OutcomeSuccessThreshold);
        Assert.Equal(50, plans[f.ClosedOfferingId].PassThreshold);
        Assert.Equal(50, plans[f.ArchivedOfferingId].PassThreshold);

        // İlk sürüm (v1) de geçmişe yazılır, ardından yeni sürüm (v2).
        Assert.Equal([1, 2], await f.Db.GradingRuleHistory.OrderBy(h => h.Version).Select(h => h.Version).ToListAsync());
        var history = await f.Db.GradingRuleHistory.SingleAsync(h => h.Version == 2);
        Assert.Equal(1, history.AppliedOfferingCount);
        Assert.True(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.GradingRuleChanged));
    }

    [Fact]
    public async Task Archived_term_cannot_be_the_effective_term()
    {
        var f = await OrgFixture.CreateAsync();
        await SeedPlansAsync(f);
        var archivedTermId = await f.Db.CourseOfferings.Where(o => o.Id == f.ArchivedOfferingId).Select(o => o.TermId).SingleAsync();

        var result = await Controller(f).Update(new UpdateGradingRuleRequest
        {
            MidtermWeight = 40, FinalWeight = 60, EffectiveFromTermId = archivedTermId
        }, default);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task Without_effective_term_existing_plans_are_unchanged()
    {
        var f = await OrgFixture.CreateAsync();
        await SeedPlansAsync(f);
        await Controller(f).Update(new UpdateGradingRuleRequest { MidtermWeight = 30, FinalWeight = 70, PassThreshold = 65 }, default);
        Assert.All(await f.Db.AssessmentPlans.AsNoTracking().ToListAsync(), p => Assert.Equal(50, p.PassThreshold));
    }

    [Fact]
    public void Exam_success_rate_uses_configured_threshold()
    {
        var exam = new Exam { Id = 1, MaxScore = 100, QuestionCount = 1, EvaluationType = EvaluationType.OpenEnded };
        var students = new[] { 55m, 65m, 75m }.Select((sc, i) => new ExamStudent
        {
            Id = i + 1, ExamId = 1, StudentNumber = $"{i}", FullName = "x", RawScore = sc, FinalExamScore = sc
        }).ToList();

        var at50 = ScoringService.BuildExamAnalysis(exam, students, [], [], [], passThresholdPercent: 50m);
        var at70 = ScoringService.BuildExamAnalysis(exam, students, [], [], [], passThresholdPercent: 70m);

        Assert.Equal(100m, at50.SuccessRate);
        Assert.Equal(33.33m, at70.SuccessRate);
    }
}
