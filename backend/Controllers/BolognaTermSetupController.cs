using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// "Dönemi Bologna'dan başlat": the department head opens a whole term from the Bologna course list in one go.
/// Head of the department or faculty management; the term must be Draft or Active (else 409 TERM_LOCKED).
/// </summary>
public sealed class BolognaTermSetupController(
    AppDbContext db, IAccessScopeService access, IBolognaTermSetupService termSetup) : ApiControllerBase
{
    [HttpGet("api/departments/{departmentId:int}/bologna-term-preview")]
    public async Task<ActionResult<TermSetupPreviewDto>> Preview(int departmentId, [FromQuery] int termId, CancellationToken ct)
    {
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct);
        if (term is null) return Failure(ServiceErrorType.NotFound, "Dönem bulunamadı.");
        if (await GuardAsync(departmentId, term.Status, ct) is { } denied) return denied;

        return FromResult(await termSetup.PreviewAsync(departmentId, term, ct));
    }

    [HttpPost("api/departments/{departmentId:int}/bologna-term-setup")]
    public async Task<ActionResult<TermSetupResultDto>> Setup(int departmentId, [FromBody] TermSetupRequest request, CancellationToken ct)
    {
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TermId, ct);
        if (term is null) return Failure(ServiceErrorType.NotFound, "Dönem bulunamadı.");
        if (await GuardAsync(departmentId, term.Status, ct) is { } denied) return denied;

        if (request.BolognaCourseIds is null || request.BolognaCourseIds.Count == 0 ||
            request.BolognaCourseIds.Count > TermSetupRequest.MaxCoursesPerRequest)
        {
            return Failure(ServiceErrorType.Validation,
                $"Bir istekte 1 ile {TermSetupRequest.MaxCoursesPerRequest} arasında ders gönderilmelidir.");
        }

        return FromResult(await termSetup.SetupAsync(departmentId, term, request.BolognaCourseIds, ct));
    }

    /// <summary>403 outside the caller's departments; 409 TERM_LOCKED for a Closed/Archived term.</summary>
    private async Task<ActionResult?> GuardAsync(int departmentId, Domain.TermStatus termStatus, CancellationToken ct) =>
        await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct)
        ?? await EnsureAsync(access, Permission.CreateOffering, new AccessTarget(departmentId, null, termStatus), ct);
}
