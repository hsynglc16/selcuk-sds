using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Notlandırma yönetmeliği. Okuma tüm oturum açmış kullanıcılara açıktır (sınav değerlendirmede gerekir);
/// güncelleme yalnızca yöneticilere aittir.
/// </summary>
[Route("api/admin/grading-rules")]
public sealed class GradingRulesController(AppDbContext db, ILogger<GradingRulesController> logger) : ApiControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<ActionResult<GradingRuleDto>> Get(CancellationToken ct)
    {
        var rule = await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        return rule is null
            ? Failure(ServiceErrorType.NotFound, "Notlandırma yönetmeliği tanımlı değil.")
            : Ok(ToDto(rule));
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

        rule.MidtermWeight = request.MidtermWeight;
        rule.FinalWeight = request.FinalWeight;
        rule.MakeupWeight = request.FinalWeight;
        rule.LetterGradeRangesJson = GradingDefaults.Serialize(ordered);

        if (isNew)
        {
            db.GradingRules.Add(rule);
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Notlandırma yönetmeliği güncellendi: Vize %{Midterm}, Final/Bütünleme %{Final}.",
            rule.MidtermWeight, rule.FinalWeight);

        return Ok(ToDto(rule));
    }

    private static GradingRuleDto ToDto(GradingRule rule) => new(
        rule.Id,
        rule.SchemeName,
        rule.MidtermWeight,
        rule.FinalWeight,
        rule.MakeupWeight,
        GradingDefaults.Deserialize(rule.LetterGradeRangesJson)
            .Select(r => new LetterGradeRangeDto(r.Letter, r.Min, r.Max))
            .ToList());
}
