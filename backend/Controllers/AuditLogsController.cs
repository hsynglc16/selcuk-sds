using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Denetim kayıtları (hoca geri bildirimi madde 8), salt okunur. Kapsam hiyerarşisi:
/// Dekanlık fakültedeki tüm kayıtları; bölüm başkanı kendi bölümündeki kullanıcıların ve derslerin kayıtlarını;
/// öğretim elemanı kendi işlemlerini ve sorumlusu olduğu derslere atadığı yardımcıların o derslerdeki işlemlerini görür.
/// Kayıtlar kullanıcıya, derse, işlem türüne ve tarihe göre filtrelenir ve Excel olarak indirilir.
/// </summary>
[Route("api/audit-logs")]
public sealed class AuditLogsController(AppDbContext db, IAccessScopeService access) : ApiControllerBase
{
    private const int MaxExportRows = 20000;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List(
        [FromQuery] int? departmentId,
        [FromQuery] string? action,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? userId,
        [FromQuery] int? offeringId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = await ScopedAsync(ct);
        query = Filter(query, departmentId, action, from, to, userId, offeringId);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var items = await Project(query.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(ct);
        return Ok(new PagedResult<AuditLogDto>(items, page, pageSize, total));
    }

    /// <summary>Same filters as the list, as an Excel file.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] int? departmentId,
        [FromQuery] string? action,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? userId,
        [FromQuery] int? offeringId,
        CancellationToken ct = default)
    {
        var query = Filter(await ScopedAsync(ct), departmentId, action, from, to, userId, offeringId);
        var rows = await Project(query.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(MaxExportRows)).ToListAsync(ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Denetim Kayıtları");
        string[] headers = ["Tarih", "Kullanıcı", "İşlem", "Ders", "Kayıt türü", "Kayıt no", "Önceki değer", "Yeni değer", "Gerekçe"];
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
        }

        sheet.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;
        var turkey = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var r = 2;
        foreach (var a in rows)
        {
            sheet.Cell(r, 1).Value = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.OccurredAt, DateTimeKind.Utc), turkey).ToString("dd.MM.yyyy HH:mm:ss");
            sheet.Cell(r, 2).Value = a.ActorFullName ?? "Sistem";
            sheet.Cell(r, 3).Value = a.Action;
            sheet.Cell(r, 4).Value = a.CourseLabel ?? string.Empty;
            sheet.Cell(r, 5).Value = EntityLabel(a.EntityType);
            sheet.Cell(r, 6).Value = a.EntityId;
            sheet.Cell(r, 7).Value = Truncate(a.OldValuesJson);
            sheet.Cell(r, 8).Value = Truncate(a.NewValuesJson);
            sheet.Cell(r, 9).Value = a.Reason ?? string.Empty;
            r++;
        }

        sheet.Columns(1, 6).AdjustToContents();
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Denetim_Kayitlari_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    /// <summary>Users and courses that appear in the caller's scope, for the filter drop-downs.</summary>
    [HttpGet("filter-options")]
    public async Task<ActionResult<AuditLogFilterOptionsDto>> FilterOptions(CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        var query = await ScopedAsync(ct);
        var actorIds = await query.Where(a => a.ActorUserId != null).Select(a => a.ActorUserId!.Value).Distinct().ToListAsync(ct);
        var offeringIds = await query.Where(a => a.OfferingId != null).Select(a => a.OfferingId!.Value).Distinct().ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => actorIds.Contains(u.Id))
            .OrderBy(u => u.FullName).Select(u => new AuditLogOptionDto(u.Id, u.FullName)).ToListAsync(ct);
        var courses = await db.CourseOfferings.AsNoTracking().Where(o => offeringIds.Contains(o.Id))
            .OrderBy(o => o.Course.CourseCode)
            .Select(o => new AuditLogOptionDto(o.Id, o.Course.CourseCode + " " + o.Course.CourseName + " (" + o.Term.AcademicYear + ")"))
            .ToListAsync(ct);
        var scope = profile.IsFacultyManagement ? "faculty" : profile.HeadOfDepartmentIds.Count > 0 ? "department" : "instructor";
        return Ok(new AuditLogFilterOptionsDto(users, courses, scope));
    }

    private async Task<IQueryable<AuditLog>> ScopedAsync(CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        var query = db.AuditLogs.AsNoTracking();
        if (profile.IsFacultyManagement)
        {
            return query;
        }

        var me = profile.UserId;
        var heads = profile.HeadOfDepartmentIds.ToList();

        // Instructor: own actions + actions of assistants in the offerings where the caller is responsible.
        var responsibleOfferings = profile.OfferingRoles.Where(kv => kv.Value == StaffRole.Responsible).Select(kv => kv.Key).ToList();
        var assistantPairs = db.OfferingStaff.AsNoTracking()
            .Where(s => responsibleOfferings.Contains(s.OfferingId) && s.Role == StaffRole.Assistant);

        return query.Where(a =>
            a.ActorUserId == me
            || (a.DepartmentId != null && heads.Contains(a.DepartmentId.Value))
            || (a.OfferingId != null && assistantPairs.Any(s => s.OfferingId == a.OfferingId && s.UserId == a.ActorUserId)));
    }

    private static IQueryable<AuditLog> Filter(IQueryable<AuditLog> query, int? departmentId, string? action, DateTime? from, DateTime? to, int? userId, int? offeringId)
    {
        if (departmentId is not null) query = query.Where(a => a.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (from is not null) query = query.Where(a => a.OccurredAt >= from);
        if (to is not null) query = query.Where(a => a.OccurredAt <= to);
        if (userId is not null) query = query.Where(a => a.ActorUserId == userId);
        if (offeringId is not null) query = query.Where(a => a.OfferingId == offeringId);
        return query;
    }

    private IQueryable<AuditLogDto> Project(IQueryable<AuditLog> query) =>
        query.Select(a => new AuditLogDto(
            a.Id, a.OccurredAt, a.ActorUserId,
            db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault(),
            a.Action, a.EntityType, a.EntityId, a.DepartmentId, a.OldValuesJson, a.NewValuesJson, a.Reason,
            a.OfferingId,
            db.CourseOfferings.Where(o => o.Id == a.OfferingId).Select(o => o.Course.CourseCode + " " + o.Course.CourseName).FirstOrDefault()));

    private static string Truncate(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length > 30000 ? value[..30000] : value;

    private static readonly Dictionary<string, string> EntityLabels = new()
    {
        ["Exam"] = "Sınav",
        ["CourseOffering"] = "Ders açılışı",
        ["CourseReport"] = "Ders raporu",
        ["AssessmentComponent"] = "Değerlendirme bileşeni",
        ["OfferingStaff"] = "Ders ekibi",
        ["User"] = "Kullanıcı",
        ["Course"] = "Katalog dersi",
        ["UserRoleAssignment"] = "Rol ataması",
        ["Department"] = "Bölüm",
        ["AcademicTerm"] = "Dönem",
        ["ImprovementAction"] = "İyileştirme önlemi",
        ["ImprovementSuggestion"] = "İyileştirme önerisi",
        ["BolognaImportBatch"] = "Bologna aktarımı",
        ["ExamResult"] = "Öğrenci sonucu",
        ["StudentExamResult"] = "Öğrenci sonucu",
        ["AssessmentPlan"] = "Değerlendirme planı",
        ["GradingRule"] = "Not politikası",
        ["OpticalFormSetting"] = "Optik form şablonu",
        ["PasswordResetRequest"] = "Şifre talebi",
    };

    /// <summary>Excel çıktısında kayıt türünün Türkçe adı.</summary>
    internal static string EntityLabel(string type) => EntityLabels.TryGetValue(type, out var label) ? label : type;
}
