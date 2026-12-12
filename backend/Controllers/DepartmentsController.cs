using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Controllers;

[Route("api/departments")]
public sealed class DepartmentsController(AppDbContext db, IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> List(CancellationToken ct) =>
        Ok(await Project(db.Departments.AsNoTracking().OrderBy(d => d.Name)).ToListAsync(ct));

    /// <summary>The Bologna site address in use (System Admin setting), e.g. to read program ids from pasted page addresses.</summary>
    [HttpGet("bologna-source")]
    public ActionResult<BolognaSourceInfoDto> BolognaSource([FromServices] BolognaSourceSettings source) =>
        Ok(new BolognaSourceInfoDto(source.BaseUrl));

    [HttpPost]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<DepartmentDto>> Create([FromBody] SaveDepartmentRequest request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Departments.AnyAsync(d => d.Code == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} kodlu bölüm zaten tanımlı.");
        }

        var facultyId = await db.Faculties.Select(f => f.Id).FirstAsync(ct);
        var department = new Department
        {
            FacultyId = facultyId, Code = code, Name = request.Name.Trim(), IsActive = request.IsActive,
            BolognaProgramId = NormalizeProgramId(request.BolognaProgramId)
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Departments.Add(department);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.DepartmentCreated, nameof(Department), department.Id,
            newValues: new { department.Code, department.Name, department.IsActive, department.BolognaProgramId }, departmentId: department.Id);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.Departments.AsNoTracking().Where(d => d.Id == department.Id)).FirstAsync(ct));
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<DepartmentDto>> Update(int id, [FromBody] SaveDepartmentRequest request, CancellationToken ct)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (department is null)
        {
            return Failure(ServiceErrorType.NotFound, "Bölüm bulunamadı.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Departments.AnyAsync(d => d.Id != id && d.Code == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} kodlu bölüm zaten tanımlı.");
        }

        var old = new { department.Code, department.Name, department.IsActive, department.BolognaProgramId };
        department.Code = code;
        department.Name = request.Name.Trim();
        department.IsActive = request.IsActive;
        department.BolognaProgramId = NormalizeProgramId(request.BolognaProgramId);
        audit.Record(AuditActions.DepartmentUpdated, nameof(Department), department.Id,
            oldValues: old, newValues: new { department.Code, department.Name, department.IsActive, department.BolognaProgramId },
            departmentId: department.Id);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.Departments.AsNoTracking().Where(d => d.Id == id)).FirstAsync(ct));
    }

    /// <summary>
    /// The request regex already rejects whitespace; an empty value clears the program id and a known
    /// old bologna.selcuk.edu.tr id is stored as its bolognayeni.selcuk.edu.tr id.
    /// </summary>
    private static string? NormalizeProgramId(string? programId) =>
        string.IsNullOrEmpty(programId) ? null : BolognaPrograms.Normalize(programId);

    private IQueryable<DepartmentDto> Project(IQueryable<Department> query) =>
        query.Select(d => new DepartmentDto(
            d.Id,
            d.Code,
            d.Name,
            d.IsActive,
            db.UserRoleAssignments
                .Where(a => a.DepartmentId == d.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                .Select(a => (int?)a.UserId)
                .FirstOrDefault(),
            db.UserRoleAssignments
                .Where(a => a.DepartmentId == d.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                .Select(a => a.User.FullName)
                .FirstOrDefault(),
            d.BolognaProgramId,
            d.BolognaSyncedAt));
}
