using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Optik form şablonları (1 tabanlı, bitiş dahil).
/// Hem çoklu şablon uçlarını (/api/admin/optical-forms) hem de aktif form uçlarını (/api/admin/optical-settings) sunar.
/// </summary>
[Route("api/admin")]
public sealed class OpticalSettingsController(AppDbContext db, ILogger<OpticalSettingsController> logger) : ApiControllerBase
{
    // ==================== ÇOKLU ŞABLON UÇLARI (/api/admin/optical-forms) ====================

    [HttpGet("optical-forms")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<OpticalFormTemplateDto>>> ListTemplates(CancellationToken ct)
    {
        var items = await db.OpticalFormSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .ToListAsync(ct);

        return Ok(items.Select(ToTemplateDto).ToList());
    }

    [HttpPost("optical-forms")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<OpticalFormTemplateDto>> CreateTemplate(
        [FromBody] SaveOpticalFormTemplateRequest request, CancellationToken ct)
    {
        var candidate = new OpticalFormSetting
        {
            Name = request.Name.Trim(),
            IsActive = request.IsActive ?? false,
            StudentNoStart = request.StudentNoStart,
            StudentNoEnd = request.StudentNoEnd,
            ExamTypeCol = request.ExamTypeCol,
            FullNameStart = request.FullNameStart,
            FullNameEnd = request.FullNameEnd,
            BookletCol = request.BookletCol,
            AnswersStart = request.AnswersStart,
            QuestionCount = request.QuestionCount
        };

        var errors = OpticalSettingsValidator.Validate(candidate);
        if (errors.Count > 0)
        {
            return ValidationFailure(errors);
        }

        var existingAll = await db.OpticalFormSettings.ToListAsync(ct);
        if (existingAll.Count == 0)
        {
            candidate.IsActive = true;
        }
        else if (candidate.IsActive)
        {
            foreach (var item in existingAll)
            {
                item.IsActive = false;
            }
        }

        db.OpticalFormSettings.Add(candidate);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Yeni optik form şablonu oluşturuldu: {Name} (Id={Id}).", candidate.Name, candidate.Id);
        return Created($"/api/admin/optical-forms/{candidate.Id}", ToTemplateDto(candidate));
    }

    [HttpPut("optical-forms/{id:int}")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<OpticalFormTemplateDto>> UpdateTemplate(
        int id, [FromBody] SaveOpticalFormTemplateRequest request, CancellationToken ct)
    {
        var existing = await db.OpticalFormSettings.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (existing is null)
        {
            return Failure(ServiceErrorType.NotFound, "Optik form şablonu bulunamadı.");
        }

        var candidate = new OpticalFormSetting
        {
            Id = existing.Id,
            Name = request.Name.Trim(),
            IsActive = request.IsActive ?? existing.IsActive,
            StudentNoStart = request.StudentNoStart,
            StudentNoEnd = request.StudentNoEnd,
            ExamTypeCol = request.ExamTypeCol,
            FullNameStart = request.FullNameStart,
            FullNameEnd = request.FullNameEnd,
            BookletCol = request.BookletCol,
            AnswersStart = request.AnswersStart,
            QuestionCount = request.QuestionCount
        };

        var errors = OpticalSettingsValidator.Validate(candidate);
        if (errors.Count > 0)
        {
            return ValidationFailure(errors);
        }

        if (request.IsActive == true && !existing.IsActive)
        {
            var others = await db.OpticalFormSettings.Where(s => s.Id != id && s.IsActive).ToListAsync(ct);
            foreach (var o in others)
            {
                o.IsActive = false;
            }
            existing.IsActive = true;
        }

        existing.Name = candidate.Name;
        existing.StudentNoStart = candidate.StudentNoStart;
        existing.StudentNoEnd = candidate.StudentNoEnd;
        existing.ExamTypeCol = candidate.ExamTypeCol;
        existing.FullNameStart = candidate.FullNameStart;
        existing.FullNameEnd = candidate.FullNameEnd;
        existing.BookletCol = candidate.BookletCol;
        existing.AnswersStart = candidate.AnswersStart;
        existing.QuestionCount = candidate.QuestionCount;

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Optik form şablonu güncellendi: {Name} (Id={Id}).", existing.Name, existing.Id);
        return Ok(ToTemplateDto(existing));
    }

    [HttpPost("optical-forms/{id:int}/set-active")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<OpticalFormTemplateDto>> SetActive(int id, CancellationToken ct)
    {
        var all = await db.OpticalFormSettings.OrderBy(s => s.Id).ToListAsync(ct);
        var target = all.FirstOrDefault(s => s.Id == id);
        if (target is null)
        {
            return Failure(ServiceErrorType.NotFound, "Optik form şablonu bulunamadı.");
        }

        foreach (var item in all)
        {
            item.IsActive = item.Id == id;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Aktif optik form şablonu değiştirildi: {Name} (Id={Id}).", target.Name, target.Id);
        return Ok(ToTemplateDto(target));
    }

    [HttpDelete("optical-forms/{id:int}")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<IActionResult> DeleteTemplate(int id, CancellationToken ct)
    {
        var all = await db.OpticalFormSettings.OrderBy(s => s.Id).ToListAsync(ct);
        var target = all.FirstOrDefault(s => s.Id == id);
        if (target is null)
        {
            return Failure(ServiceErrorType.NotFound, "Optik form şablonu bulunamadı.");
        }

        if (all.Count <= 1)
        {
            return Failure(ServiceErrorType.Validation, "Sistemde en az bir optik form şablonu bulunmalıdır.");
        }

        bool wasActive = target.IsActive;
        db.OpticalFormSettings.Remove(target);

        if (wasActive)
        {
            var nextActive = all.First(s => s.Id != id);
            nextActive.IsActive = true;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Optik form şablonu silindi: {Name} (Id={Id}).", target.Name, id);
        return NoContent();
    }

    // ==================== AKTİF FORM UÇLARI (/api/admin/optical-settings) ====================

    [HttpGet("optical-settings")]
    [Authorize]
    public async Task<ActionResult<OpticalFormSettingsDto>> Get(CancellationToken ct)
    {
        var settings = await db.OpticalFormSettings
            .AsNoTracking()
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.Id)
            .FirstOrDefaultAsync(ct);

        return settings is null
            ? Failure(ServiceErrorType.NotFound, "Optik form ayarları tanımlı değil.")
            : Ok(ToDto(settings));
    }

    [HttpPut("optical-settings")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<OpticalFormSettingsDto>> Update(
        [FromBody] UpdateOpticalFormSettingsRequest request, CancellationToken ct)
    {
        var settings = await db.OpticalFormSettings
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.Id)
            .FirstOrDefaultAsync(ct);

        int examTypeCol = request.ExamTypeCol ?? request.ExamTypeStart ?? settings?.ExamTypeCol ?? 10;
        int bookletCol = request.BookletCol ?? request.BookletStart ?? settings?.BookletCol ?? 41;
        int questionCount = request.QuestionCount ?? settings?.QuestionCount ?? 25;

        var candidate = new OpticalFormSetting
        {
            Name = string.IsNullOrWhiteSpace(request.Name) ? (settings?.Name ?? "Selçuk Standart Optik Form") : request.Name.Trim(),
            IsActive = request.IsActive ?? (settings?.IsActive ?? true),
            StudentNoStart = request.StudentNoStart,
            StudentNoEnd = request.StudentNoEnd,
            ExamTypeCol = examTypeCol,
            FullNameStart = request.FullNameStart,
            FullNameEnd = request.FullNameEnd,
            BookletCol = bookletCol,
            AnswersStart = request.AnswersStart,
            QuestionCount = questionCount
        };

        var errors = OpticalSettingsValidator.Validate(candidate);
        if (errors.Count > 0)
        {
            return ValidationFailure(errors);
        }

        if (settings is null)
        {
            settings = candidate;
            settings.IsActive = true;
            db.OpticalFormSettings.Add(settings);
        }
        else
        {
            settings.Name = candidate.Name;
            settings.StudentNoStart = candidate.StudentNoStart;
            settings.StudentNoEnd = candidate.StudentNoEnd;
            settings.ExamTypeCol = candidate.ExamTypeCol;
            settings.FullNameStart = candidate.FullNameStart;
            settings.FullNameEnd = candidate.FullNameEnd;
            settings.BookletCol = candidate.BookletCol;
            settings.AnswersStart = candidate.AnswersStart;
            settings.QuestionCount = candidate.QuestionCount;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Optik form ayarları güncellendi.");
        return Ok(ToDto(settings));
    }

    private static OpticalFormTemplateDto ToTemplateDto(OpticalFormSetting s) => new(
        s.Id,
        s.Name,
        s.IsActive,
        s.StudentNoStart,
        s.StudentNoEnd,
        s.ExamTypeCol,
        s.FullNameStart,
        s.FullNameEnd,
        s.BookletCol,
        s.AnswersStart,
        s.QuestionCount,
        s.AnswersEnd);

    private static OpticalFormSettingsDto ToDto(OpticalFormSetting s) => new(
        s.Id,
        s.Name,
        s.IsActive,
        s.StudentNoStart,
        s.StudentNoEnd,
        s.ExamTypeCol,
        s.FullNameStart,
        s.FullNameEnd,
        s.BookletCol,
        s.AnswersStart,
        s.QuestionCount,
        s.AnswersEnd,
        s.ExamTypeStart,
        s.ExamTypeEnd,
        s.BookletStart,
        s.BookletEnd);
}
