using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

[Route("api/terms")]
public sealed class TermsController(AppDbContext db, IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TermDto>>> List(CancellationToken ct)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .OrderByDescending(t => t.AcademicYear).ThenByDescending(t => t.Season)
            .ToListAsync(ct);
        return Ok(terms.Select(ToDto).ToList());
    }

    [HttpPost]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<TermDto>> Create([FromBody] CreateTermRequest request, CancellationToken ct)
    {
        if (AcademicYearFormat.Validate(request.AcademicYear) is { } yearError)
        {
            return Failure(ServiceErrorType.Validation, yearError);
        }

        if (request.EndDate <= request.StartDate)
        {
            return Failure(ServiceErrorType.Validation, "Dönem bitiş tarihi başlangıç tarihinden sonra olmalıdır.");
        }

        var year = request.AcademicYear.Trim();
        var facultyId = await db.Faculties.Select(f => f.Id).FirstAsync(ct);
        if (await db.AcademicTerms.AnyAsync(t => t.FacultyId == facultyId && t.AcademicYear == year && t.Season == request.Season, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{TermLabels.Format(year, request.Season)} dönemi zaten tanımlı.");
        }

        var term = new AcademicTerm
        {
            FacultyId = facultyId,
            AcademicYear = year,
            Season = request.Season,
            Status = TermStatus.Draft,
            StartDate = request.StartDate,
            EndDate = request.EndDate
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.AcademicTerms.Add(term);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.TermCreated, nameof(AcademicTerm), term.Id,
            newValues: new { term.AcademicYear, term.Season, term.StartDate, term.EndDate });
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(ToDto(term));
    }

    /// <summary>Dönemi bir sonraki duruma taşır: Taslak → Aktif → Kapalı → Arşiv. Geri dönüş yoktur.</summary>
    [HttpPost("{id:int}/advance")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<TermDto>> Advance(int id, CancellationToken ct)
    {
        var term = await db.AcademicTerms.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (term is null)
        {
            return Failure(ServiceErrorType.NotFound, "Dönem bulunamadı.");
        }

        TermStatus? next = term.Status switch
        {
            TermStatus.Draft => TermStatus.Active,
            TermStatus.Active => TermStatus.Closed,
            TermStatus.Closed => TermStatus.Archived,
            _ => null
        };

        if (next is null)
        {
            return Failure(ServiceErrorType.Conflict, "Arşivlenmiş dönem değiştirilemez.", ErrorCodes.TermLocked);
        }

        var old = term.Status;
        term.Status = next.Value;
        audit.Record(AuditActions.TermStatusChanged, nameof(AcademicTerm), term.Id,
            oldValues: new { Status = old }, newValues: new { term.Status });
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(term));
    }

    private static TermDto ToDto(AcademicTerm t) =>
        new(t.Id, t.AcademicYear, t.Season, t.Status, t.StartDate, t.EndDate, TermLabels.Format(t.AcademicYear, t.Season));
}
