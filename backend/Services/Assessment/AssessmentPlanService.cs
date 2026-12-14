using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Assessment;

public interface IAssessmentPlanService
{
    Task<AssessmentPlan> GetOrCreatePlanAsync(int offeringId, CancellationToken ct = default);
    Task<AssessmentPlanDto> GetPlanAsync(int offeringId, CancellationToken ct = default);
    Task<ServiceResult<AssessmentPlanDto>> UpdatePlanAsync(int offeringId, SaveAssessmentPlanRequest request, CancellationToken ct = default);
    Task<ServiceResult<DirectScoresDto>> GetDirectScoresAsync(int offeringId, int componentId, CancellationToken ct = default);
    Task<ServiceResult<DirectScoresDto>> SaveDirectScoresAsync(int offeringId, int componentId, SaveDirectScoresRequest request, CancellationToken ct = default);
}

public sealed class AssessmentPlanService(AppDbContext db, ICurrentUser currentUser, IAuditLogger audit) : IAssessmentPlanService
{
    public const string ComponentHasScores = "COMPONENT_HAS_SCORES";
    public const string InvalidPlan = "INVALID_PLAN";

    public async Task<AssessmentPlan> GetOrCreatePlanAsync(int offeringId, CancellationToken ct = default)
    {
        var plan = await db.AssessmentPlans
            .Include(p => p.Components)
            .FirstOrDefaultAsync(p => p.OfferingId == offeringId, ct);
        if (plan is not null)
        {
            return plan;
        }

        // Defaults and letter ranges come from the faculty grading rule in force at creation time.
        var rule = await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        var midterm = rule?.MidtermWeight ?? GradingDefaults.MidtermWeight;
        var final = rule?.FinalWeight ?? GradingDefaults.FinalWeight;
        var ranges = rule is null ? GradingDefaults.LetterGradeRanges : GradingDefaults.Deserialize(rule.LetterGradeRangesJson);
        if (ranges.Count == 0)
        {
            ranges = GradingDefaults.LetterGradeRanges;
        }

        var now = DateTime.UtcNow;
        plan = new AssessmentPlan
        {
            OfferingId = offeringId,
            LetterGradeRangesJson = GradingDefaults.Serialize(ranges),
            PassThreshold = rule?.PassThreshold ?? 50,
            OutcomeSuccessThreshold = rule?.OutcomeSuccessThreshold ?? 50,
            GradingRuleVersion = rule?.Version,
            CreatedAt = now,
            UpdatedAt = now
        };
        var finalComponent = new AssessmentComponent { Name = "Final", Type = AssessmentComponentType.Final, Weight = final, OrderNo = 2 };
        plan.Components.Add(new AssessmentComponent { Name = "Vize", Type = AssessmentComponentType.Midterm, Weight = midterm, OrderNo = 1 });
        plan.Components.Add(finalComponent);
        db.AssessmentPlans.Add(plan);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Parallel first requests for the same offering (the page loads several queries at once) all try to create
            // the plan; the unique OfferingId index keeps one. Drop ours and use the plan the other request created.
            db.Entry(plan).State = EntityState.Detached;
            foreach (var component in plan.Components) db.Entry(component).State = EntityState.Detached;
            return await db.AssessmentPlans.Include(p => p.Components).FirstOrDefaultAsync(p => p.OfferingId == offeringId, ct)
                ?? throw new InvalidOperationException($"Assessment plan of offering {offeringId} could not be created.");
        }

        plan.Components.Add(new AssessmentComponent
        {
            Name = "Bütünleme",
            Type = AssessmentComponentType.Makeup,
            Weight = 0,
            ReplacesComponentId = finalComponent.Id,
            OrderNo = 3
        });
        await db.SaveChangesAsync(ct);
        return plan;
    }

    public async Task<AssessmentPlanDto> GetPlanAsync(int offeringId, CancellationToken ct = default)
    {
        var plan = await GetOrCreatePlanAsync(offeringId, ct);
        return await ToDtoAsync(plan, ct);
    }

    public async Task<ServiceResult<AssessmentPlanDto>> UpdatePlanAsync(
        int offeringId, SaveAssessmentPlanRequest request, CancellationToken ct = default)
    {
        var inputs = request.Components
            .Select(c => new PlanComponentInput(c.Id, c.Name?.Trim() ?? string.Empty, c.Type, c.Weight, c.ReplacesIndex,
                c.ParentIndex, c.GroupWeight))
            .ToList();
        var existingPlan = await db.AssessmentPlans.AsNoTracking().FirstOrDefaultAsync(p => p.OfferingId == offeringId, ct);
        var bonusMax = request.BonusMaxPoints ?? existingPlan?.BonusMaxPoints ?? 5m;
        var errors = AssessmentPlanRules.Validate(inputs, bonusMax);
        if (errors.Count > 0)
        {
            return ServiceResult<AssessmentPlanDto>.Fail(ServiceErrorType.Validation, string.Join(" ", errors), InvalidPlan);
        }

        var plan = await GetOrCreatePlanAsync(offeringId, ct);
        var scored = await ScoredComponentIdsAsync(plan, ct);
        var keptIds = inputs.Where(i => i.Id is not null).Select(i => i.Id!.Value).ToHashSet();

        foreach (var removed in plan.Components.Where(c => !keptIds.Contains(c.Id)))
        {
            if (scored.Contains(removed.Id))
            {
                return ServiceResult<AssessmentPlanDto>.Fail(ServiceErrorType.Conflict,
                    $"'{removed.Name}' bileşeninin notları girilmiş; silinemez.", ComponentHasScores);
            }
        }

        foreach (var input in inputs.Where(i => i.Id is not null))
        {
            var existing = plan.Components.FirstOrDefault(c => c.Id == input.Id);
            if (existing is null)
            {
                return ServiceResult<AssessmentPlanDto>.Fail(ServiceErrorType.Validation, "Bileşen bu plana ait değil.", InvalidPlan);
            }

            if (existing.Type != input.Type && scored.Contains(existing.Id))
            {
                return ServiceResult<AssessmentPlanDto>.Fail(ServiceErrorType.Conflict,
                    $"'{existing.Name}' bileşeninin notları girilmiş; türü değiştirilemez.", ComponentHasScores);
            }
        }

        var oldValues = Describe(plan.Components);

        // Detach replacement links first so components can be removed/re-linked freely.
        foreach (var c in plan.Components)
        {
            c.ReplacesComponentId = null;
            c.ParentComponentId = null;
        }

        await db.SaveChangesAsync(ct);

        var removedComponents = plan.Components.Where(c => !keptIds.Contains(c.Id)).ToList();
        foreach (var r in removedComponents)
        {
            plan.Components.Remove(r);
            db.AssessmentComponents.Remove(r);
        }

        // Temporary names avoid unique (PlanId, Name) clashes while renaming/swapping.
        var tempIndex = 0;
        foreach (var c in plan.Components)
        {
            c.Name = $"__tmp_{++tempIndex}_{c.Id}";
        }

        await db.SaveChangesAsync(ct);

        var entities = new List<AssessmentComponent>(inputs.Count);
        for (var i = 0; i < inputs.Count; i++)
        {
            var input = inputs[i];
            var entity = input.Id is int id ? plan.Components.First(c => c.Id == id) : new AssessmentComponent();
            entity.Name = input.Name;
            entity.Type = input.Type;
            entity.Weight = AssessmentPlanRules.IsTopLevel(input) ? input.Weight : 0;
            var hasChildren = inputs.Any(x => x.ParentIndex == i);
            entity.GroupWeight = input.ParentIndex is not null || hasChildren ? input.GroupWeight : 0;
            entity.OrderNo = i + 1;
            if (input.Id is null)
            {
                plan.Components.Add(entity);
            }

            entities.Add(entity);
        }

        plan.BonusMaxPoints = bonusMax;
        plan.UpdatedAt = DateTime.UtcNow;
        plan.UpdatedById = currentUser.UserId;
        await db.SaveChangesAsync(ct);

        for (var i = 0; i < inputs.Count; i++)
        {
            if (inputs[i].ReplacesIndex is int target)
            {
                entities[i].ReplacesComponentId = entities[target].Id;
            }

            if (inputs[i].ParentIndex is int parent)
            {
                entities[i].ParentComponentId = entities[parent].Id;
            }
        }

        var offering = await db.CourseOfferings.AsNoTracking().Include(o => o.Course).FirstAsync(o => o.Id == offeringId, ct);
        audit.Record(AuditActions.AssessmentPlanChanged, "CourseOffering", offeringId,
            new { components = oldValues }, new { components = Describe(plan.Components) },
            departmentId: offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return ServiceResult<AssessmentPlanDto>.Ok(await ToDtoAsync(plan, ct));
    }

    public async Task<ServiceResult<DirectScoresDto>> GetDirectScoresAsync(int offeringId, int componentId, CancellationToken ct = default)
    {
        var plan = await GetOrCreatePlanAsync(offeringId, ct);
        var component = plan.Components.FirstOrDefault(c => c.Id == componentId);
        if (component is null || AssessmentPlanRules.ExamBacked.Contains(component.Type))
        {
            return ServiceResult<DirectScoresDto>.Fail(ServiceErrorType.NotFound, "Doğrudan not girilen bir bileşen bulunamadı.");
        }

        var existing = await db.ComponentScores.AsNoTracking().Where(s => s.ComponentId == componentId).ToListAsync(ct);
        var roster = await RosterAsync(offeringId, ct);
        var rows = new Dictionary<string, DirectScoreRowDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var (no, name) in roster)
        {
            rows[no] = new DirectScoreRowDto(no, name, null);
        }

        foreach (var s in existing)
        {
            rows[s.StudentNumber] = new DirectScoreRowDto(s.StudentNumber, s.FullName, s.Score);
        }

        return ServiceResult<DirectScoresDto>.Ok(new DirectScoresDto(
            component.Id, component.Name, rows.Values.OrderBy(r => r.StudentNumber, StringComparer.Ordinal).ToList()));
    }

    public async Task<ServiceResult<DirectScoresDto>> SaveDirectScoresAsync(
        int offeringId, int componentId, SaveDirectScoresRequest request, CancellationToken ct = default)
    {
        var plan = await GetOrCreatePlanAsync(offeringId, ct);
        var component = plan.Components.FirstOrDefault(c => c.Id == componentId);
        if (component is null || AssessmentPlanRules.ExamBacked.Contains(component.Type))
        {
            return ServiceResult<DirectScoresDto>.Fail(ServiceErrorType.NotFound, "Doğrudan not girilen bir bileşen bulunamadı.");
        }

        if (component.Type == AssessmentComponentType.Bonus &&
            request.Rows.Any(r => r.Score is not null && (r.Score < 0m || r.Score > plan.BonusMaxPoints)))
        {
            return ServiceResult<DirectScoresDto>.Fail(ServiceErrorType.Validation,
                $"Bonus puanı 0 ile plandaki üst sınır ({plan.BonusMaxPoints:0.##}) arasında olmalıdır.");
        }

        if (request.Rows.Select(r => r.StudentNumber.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Rows.Count)
        {
            return ServiceResult<DirectScoresDto>.Fail(ServiceErrorType.Validation, "Aynı öğrenci numarası birden fazla kez gönderildi.");
        }

        var existing = await db.ComponentScores.Where(s => s.ComponentId == componentId).ToListAsync(ct);
        var byNo = existing.ToDictionary(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase);
        var changes = new List<object>();
        var now = DateTime.UtcNow;
        // Ad gönderilmezse sınıf listesindeki ad kullanılır (kayıtlı ad hiçbir zaman boşaltılmaz).
        var rosterNames = (await RosterAsync(offeringId, ct))
            .GroupBy(r => r.No, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

        foreach (var row in request.Rows)
        {
            var no = row.StudentNumber.Trim();
            var score = row.Score is null ? (decimal?)null : Math.Round(row.Score.Value, 2, MidpointRounding.AwayFromZero);
            if (byNo.TryGetValue(no, out var entity))
            {
                if (entity.Score == score)
                {
                    continue;
                }

                changes.Add(new { studentNumber = no, oldScore = entity.Score, newScore = score });
                entity.Score = score;
                if (!string.IsNullOrWhiteSpace(row.FullName))
                {
                    entity.FullName = row.FullName.Trim();
                }
                else if (string.IsNullOrWhiteSpace(entity.FullName) && rosterNames.TryGetValue(no, out var rosterName))
                {
                    entity.FullName = rosterName;
                }
            }
            else
            {
                entity = new ComponentScore
                {
                    ComponentId = componentId,
                    StudentNumber = no,
                    FullName = !string.IsNullOrWhiteSpace(row.FullName) ? row.FullName.Trim() : rosterNames.GetValueOrDefault(no) ?? string.Empty,
                    Score = score
                };
                db.ComponentScores.Add(entity);
                byNo[no] = entity;
                if (score is not null)
                {
                    changes.Add(new { studentNumber = no, oldScore = (decimal?)null, newScore = score });
                }
            }

            entity.UpdatedAt = now;
            entity.UpdatedById = currentUser.UserId;
        }

        if (changes.Count > 0)
        {
            var offering = await db.CourseOfferings.AsNoTracking().Include(o => o.Course).FirstAsync(o => o.Id == offeringId, ct);
            audit.Record(AuditActions.ComponentScoresUpdated, "AssessmentComponent", componentId,
                null, new { component = component.Name, changes }, request.Reason, offering.Course.DepartmentId);
        }

        await db.SaveChangesAsync(ct);
        return await GetDirectScoresAsync(offeringId, componentId, ct);
    }

    /// <summary>Students known to the offering: every exam's class list.</summary>
    private async Task<List<(string No, string Name)>> RosterAsync(int offeringId, CancellationToken ct)
    {
        var students = await db.ExamStudents.AsNoTracking()
            .Where(s => s.Exam.OfferingId == offeringId)
            .Select(s => new { s.StudentNumber, s.FullName })
            .ToListAsync(ct);
        return students
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.First().FullName))
            .ToList();
    }

    private async Task<HashSet<int>> ScoredComponentIdsAsync(AssessmentPlan plan, CancellationToken ct)
    {
        var examTypes = await db.Exams.AsNoTracking()
            .Where(e => e.OfferingId == plan.OfferingId && e.Students.Any())
            .Select(e => e.ExamType)
            .ToListAsync(ct);
        var ids = plan.Components.Select(c => c.Id).ToList();
        var direct = await db.ComponentScores.AsNoTracking()
            .Where(s => ids.Contains(s.ComponentId) && s.Score != null)
            .Select(s => s.ComponentId)
            .Distinct()
            .ToListAsync(ct);

        var result = direct.ToHashSet();
        foreach (var c in plan.Components)
        {
            if (ExamTypeOf(c.Type) is ExamType t && examTypes.Contains(t))
            {
                result.Add(c.Id);
            }
        }

        return result;
    }

    public static ExamType? ExamTypeOf(AssessmentComponentType type) => type switch
    {
        AssessmentComponentType.Midterm => ExamType.Midterm,
        AssessmentComponentType.Final => ExamType.Final,
        AssessmentComponentType.Makeup => ExamType.Makeup,
        _ => null
    };

    private async Task<AssessmentPlanDto> ToDtoAsync(AssessmentPlan plan, CancellationToken ct)
    {
        var exams = await db.Exams.AsNoTracking()
            .Where(e => e.OfferingId == plan.OfferingId)
            .Select(e => new { e.Id, e.ExamType, e.IsCompleted })
            .ToListAsync(ct);
        var scored = await ScoredComponentIdsAsync(plan, ct);
        var components = plan.Components
            .OrderBy(c => c.OrderNo)
            .Select(c =>
            {
                var examType = ExamTypeOf(c.Type);
                var exam = examType is null ? null : exams.FirstOrDefault(e => e.ExamType == examType);
                return new AssessmentComponentDto(c.Id, c.Name, c.Type, c.Weight, c.ReplacesComponentId, c.OrderNo,
                    examType is not null, exam?.Id, exam?.IsCompleted ?? false, scored.Contains(c.Id),
                    c.ParentComponentId, c.GroupWeight);
            })
            .ToList();
        var ranges = GradingDefaults.Deserialize(plan.LetterGradeRangesJson)
            .Select(r => new LetterRangeDto(r.Letter, r.Min, r.Max))
            .ToList();
        return new AssessmentPlanDto(plan.OfferingId, components, ranges, plan.UpdatedAt, plan.BonusMaxPoints);
    }

    private static List<object> Describe(IEnumerable<AssessmentComponent> components) =>
        components.OrderBy(c => c.OrderNo)
            .Select(c => (object)new { c.Name, Type = c.Type.ToString(), c.Weight, replaces = c.ReplacesComponentId, group = c.ParentComponentId, c.GroupWeight })
            .ToList();
}
