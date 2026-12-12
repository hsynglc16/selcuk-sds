using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Notlandırma yönetmeliği. Okuma tüm oturum açmış kullanıcılara açıktır (sınav değerlendirmede gerekir);
/// güncelleme yalnızca yöneticilere aittir.
/// </summary>
[Route("api/admin/grading-rules")]
public sealed class GradingRulesController(
    AppDbContext db, ILogger<GradingRulesController> logger,
    SelcukSDS.Api.Services.Audit.IAuditLogger audit, ICurrentUser currentUser) : ApiControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<ActionResult<GradingRuleDto>> Get(CancellationToken ct)
    {
        var rule = await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        if (rule is null)
        {
            return Failure(ServiceErrorType.NotFound, "Notlandırma yönetmeliği tanımlı değil.");
        }

        var term = rule.EffectiveFromTermId is int tid
            ? await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tid, ct)
            : null;
        return Ok(ToDto(rule, term is null ? null : $"{term.AcademicYear} {SeasonLabel(term.Season)}"));
    }

    /// <summary>Vize + Final = %100 olmalıdır; bütünleme ağırlığı otomatik olarak final ağırlığına eşitlenir.</summary>
    [HttpPut]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<GradingRuleDto>> Update([FromBody] UpdateGradingRuleRequest request, CancellationToken ct)
    {
        var rule = await db.GradingRules.OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        var isNew = rule is null;
        rule ??= new GradingRule
        {
            SchemeName = GradingDefaults.SchemeName,
            LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges)
        };

        var ranges = request.LetterGradeRanges is null
            ? GradingDefaults.Deserialize(rule.LetterGradeRangesJson)
            : request.LetterGradeRanges
                .Select(r => new LetterGradeRange((r.Letter ?? string.Empty).Trim().ToUpperInvariant(), r.Min, r.Max))
                .ToList();

        var errors = GradingRuleValidator.Validate(request.MidtermWeight, request.FinalWeight, ranges);
        if (errors.Count > 0)
        {
            return ValidationFailure(errors);
        }

        // Kanonik sırada (AA → FF) sakla.
        var ordered = GradingDefaults.LetterOrder.Select(l => ranges.Single(r => r.Letter == l)).ToList();

        if (!string.IsNullOrWhiteSpace(request.SchemeName))
        {
            rule.SchemeName = request.SchemeName.Trim();
        }

        var thresholdErrors = new List<string>();
        if (request.PassThreshold is < 1 or > 100) thresholdErrors.Add("Sınav başarı eşiği 1–100 arasında olmalıdır.");
        if (request.OutcomeSuccessThreshold is < 1 or > 100) thresholdErrors.Add("Öğrenme çıktısı başarı eşiği 1–100 arasında olmalıdır.");
        AcademicTerm? effectiveTerm = null;
        if (request.EffectiveFromTermId is int termId)
        {
            effectiveTerm = await db.AcademicTerms.FirstOrDefaultAsync(t => t.Id == termId, ct);
            if (effectiveTerm is null) thresholdErrors.Add("Yürürlük dönemi bulunamadı.");
            else if (effectiveTerm.Status is TermStatus.Closed or TermStatus.Archived)
                thresholdErrors.Add("Kapanmış veya arşivlenmiş bir dönem yürürlük dönemi olamaz; geçmiş sonuçlar değiştirilemez.");
        }

        if (thresholdErrors.Count > 0)
        {
            return ValidationFailure(thresholdErrors);
        }

        var old = isNew ? null : ToDto(rule);
        // Geçmiş tutulmaya başlamadan önceki (ilk) sürüm de geçmişte görünsün.
        if (!isNew && !await db.GradingRuleHistory.AnyAsync(ct))
        {
            db.GradingRuleHistory.Add(new GradingRuleHistory
            {
                Version = rule.Version,
                SnapshotJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    rule.MidtermWeight, rule.FinalWeight, rule.PassThreshold, rule.OutcomeSuccessThreshold,
                    LetterGradeRanges = GradingDefaults.Deserialize(rule.LetterGradeRangesJson)
                }),
                EffectiveFromTermId = rule.EffectiveFromTermId,
                AppliedOfferingCount = 0,
                ChangedAt = rule.UpdatedAt,
                ChangedById = rule.UpdatedById
            });
        }
        rule.MidtermWeight = request.MidtermWeight;
        rule.FinalWeight = request.FinalWeight;
        rule.MakeupWeight = request.FinalWeight;
        rule.LetterGradeRangesJson = GradingDefaults.Serialize(ordered);
        if (request.PassThreshold is int pass) rule.PassThreshold = pass;
        if (request.OutcomeSuccessThreshold is int outcome) rule.OutcomeSuccessThreshold = outcome;
        rule.Version = isNew ? 1 : rule.Version + 1;
        rule.EffectiveFromTermId = effectiveTerm?.Id;
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedById = currentUser.UserId;

        if (isNew)
        {
            db.GradingRules.Add(rule);
        }

        // Yürürlük dönemi verildiyse: o dönem ve sonrasındaki açık dönemlerin planlarına harf aralıkları ve eşikler uygulanır.
        var applied = 0;
        if (effectiveTerm is not null)
        {
            var plans = await db.AssessmentPlans
                .Where(p => (p.Offering.Term.Status == TermStatus.Draft || p.Offering.Term.Status == TermStatus.Active)
                            && p.Offering.Term.FacultyId == effectiveTerm.FacultyId
                            && p.Offering.Term.StartDate >= effectiveTerm.StartDate)
                .ToListAsync(ct);
            foreach (var plan in plans)
            {
                plan.LetterGradeRangesJson = rule.LetterGradeRangesJson;
                plan.PassThreshold = rule.PassThreshold;
                plan.OutcomeSuccessThreshold = rule.OutcomeSuccessThreshold;
                plan.GradingRuleVersion = rule.Version;
                plan.UpdatedAt = DateTime.UtcNow;
            }

            applied = plans.Count;
        }

        var termLabel = effectiveTerm is null ? null : $"{effectiveTerm.AcademicYear} {SeasonLabel(effectiveTerm.Season)}";
        db.GradingRuleHistory.Add(new GradingRuleHistory
        {
            Version = rule.Version,
            SnapshotJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                rule.MidtermWeight, rule.FinalWeight, rule.PassThreshold, rule.OutcomeSuccessThreshold,
                LetterGradeRanges = ordered
            }),
            EffectiveFromTermId = effectiveTerm?.Id,
            EffectiveFromTermLabel = termLabel,
            AppliedOfferingCount = applied,
            ChangedAt = DateTime.UtcNow,
            ChangedById = currentUser.UserId
        });
        audit.Record(AuditActions.GradingRuleChanged, nameof(GradingRule), rule.Id == 0 ? "yeni" : rule.Id,
            oldValues: old, newValues: new
            {
                rule.Version, rule.MidtermWeight, rule.FinalWeight, rule.PassThreshold, rule.OutcomeSuccessThreshold,
                YururlukDonemi = termLabel, UygulananDersPlani = applied
            });

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Notlandırma yönetmeliği güncellendi (sürüm {Version}): Vize %{Midterm}, Final/Bütünleme %{Final}.",
            rule.Version, rule.MidtermWeight, rule.FinalWeight);

        return Ok(ToDto(rule, termLabel));
    }

    /// <summary>Not politikasının sürüm geçmişi (en yeni önce).</summary>
    [HttpGet("history")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<GradingRuleHistoryDto>>> History(CancellationToken ct)
    {
        var rows = await db.GradingRuleHistory.AsNoTracking().OrderByDescending(h => h.Version).ThenByDescending(h => h.Id).Take(50).ToListAsync(ct);
        var ids = rows.Where(r => r.ChangedById != null).Select(r => r.ChangedById!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return Ok(rows.Select(r =>
        {
            var snap = System.Text.Json.JsonSerializer.Deserialize<HistorySnapshot>(r.SnapshotJson, SnapshotJson) ?? new HistorySnapshot();
            return new GradingRuleHistoryDto(r.Version, r.ChangedAt, r.ChangedById is int id ? names.GetValueOrDefault(id) : null,
                r.EffectiveFromTermLabel, r.AppliedOfferingCount, snap.MidtermWeight, snap.FinalWeight, snap.PassThreshold,
                snap.OutcomeSuccessThreshold, (snap.LetterGradeRanges ?? []).Select(x => new LetterGradeRangeDto(x.Letter, x.Min, x.Max)).ToList());
        }).ToList());
    }

    private static readonly System.Text.Json.JsonSerializerOptions SnapshotJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private sealed class HistorySnapshot
    {
        public int MidtermWeight { get; set; }
        public int FinalWeight { get; set; }
        public int PassThreshold { get; set; } = 50;
        public int OutcomeSuccessThreshold { get; set; } = 50;
        public List<LetterGradeRange>? LetterGradeRanges { get; set; }
    }

    private static string SeasonLabel(TermSeason season) => season switch
    {
        TermSeason.Fall => "Güz",
        TermSeason.Spring => "Bahar",
        _ => "Yaz"
    };

    private static GradingRuleDto ToDto(GradingRule rule, string? effectiveTermLabel = null) => new(
        rule.Id,
        rule.SchemeName,
        rule.MidtermWeight,
        rule.FinalWeight,
        rule.MakeupWeight,
        GradingDefaults.Deserialize(rule.LetterGradeRangesJson)
            .Select(r => new LetterGradeRangeDto(r.Letter, r.Min, r.Max))
            .ToList(),
        rule.PassThreshold,
        rule.OutcomeSuccessThreshold,
        rule.Version,
        rule.EffectiveFromTermId,
        effectiveTermLabel,
        rule.UpdatedAt);
}
