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

[Route("api/role-assignments")]
[Authorize(Policy = Policies.FacultyManagement)]
public sealed class RoleAssignmentsController(AppDbContext db, ICurrentUser currentUser, IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RoleAssignmentDto>>> List([FromQuery] bool includeRevoked, CancellationToken ct)
    {
        var query = db.UserRoleAssignments.AsNoTracking();
        if (!includeRevoked)
        {
            query = query.Where(a => a.RevokedAt == null);
        }

        return Ok(await Project(query.OrderByDescending(a => a.AssignedAt)).ToListAsync(ct));
    }

    [HttpPost]
    public async Task<ActionResult<RoleAssignmentDto>> Assign([FromBody] AssignRoleRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user is null || !user.IsActive)
        {
            return Failure(ServiceErrorType.Validation, "Kullanıcı bulunamadı veya pasif.");
        }

        var assignment = new UserRoleAssignment
        {
            UserId = user.Id,
            Role = request.Role,
            AssignedById = currentUser.RequireUserId(),
            AssignedAt = DateTime.UtcNow
        };

        if (request.Role == OrgRole.DepartmentHead)
        {
            if (request.DepartmentId is not int departmentId || !await db.Departments.AnyAsync(d => d.Id == departmentId, ct))
            {
                return Failure(ServiceErrorType.Validation, "Bölüm başkanlığı için geçerli bir bölüm seçilmelidir.");
            }

            if (await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == departmentId && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
            {
                return Failure(ServiceErrorType.Conflict, "Bu bölümün zaten aktif bir başkanı var. Önce mevcut başkanın rolünü kaldırın.");
            }

            assignment.DepartmentId = departmentId;
        }
        else
        {
            if (request.DepartmentId is not null)
            {
                return Failure(ServiceErrorType.Validation, "Dekanlık rolü bölüme bağlı değildir; bölüm seçilmemelidir.");
            }

            if (await db.UserRoleAssignments.AnyAsync(a => a.UserId == user.Id && a.Role == OrgRole.FacultyManagement && a.RevokedAt == null, ct))
            {
                return Failure(ServiceErrorType.Conflict, "Kullanıcı zaten Dekanlık rolünde.");
            }

            assignment.FacultyId = await db.Faculties.Select(f => f.Id).FirstAsync(ct);
        }

        user.SecurityStamp = SecurityStamps.New();

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.UserRoleAssignments.Add(assignment);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.OrgRoleAssigned, nameof(UserRoleAssignment), assignment.Id,
            newValues: new { assignment.UserId, assignment.Role, assignment.DepartmentId }, departmentId: assignment.DepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.UserRoleAssignments.AsNoTracking().Where(a => a.Id == assignment.Id)).FirstAsync(ct));
    }

    [HttpPost("{id:int}/revoke")]
    public async Task<ActionResult<RoleAssignmentDto>> Revoke(int id, CancellationToken ct)
    {
        var assignment = await db.UserRoleAssignments.Include(a => a.User).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (assignment is null)
        {
            return Failure(ServiceErrorType.NotFound, "Rol ataması bulunamadı.");
        }

        if (assignment.RevokedAt is not null)
        {
            return Failure(ServiceErrorType.Conflict, "Bu rol zaten kaldırılmış.");
        }

        var actorId = currentUser.RequireUserId();
        if (assignment.UserId == actorId)
        {
            return Failure(ServiceErrorType.Conflict, "Kendi rolünüzü kaldıramazsınız.");
        }

        if (assignment.Role == OrgRole.FacultyManagement &&
            await db.UserRoleAssignments.CountAsync(a => a.Role == OrgRole.FacultyManagement && a.RevokedAt == null, ct) <= 1)
        {
            return Failure(ServiceErrorType.Conflict, "Sistemde en az bir Dekanlık yetkilisi kalmalıdır.");
        }

        assignment.RevokedAt = DateTime.UtcNow;
        assignment.RevokedById = actorId;
        assignment.User.SecurityStamp = SecurityStamps.New();
        audit.Record(AuditActions.OrgRoleRevoked, nameof(UserRoleAssignment), assignment.Id,
            oldValues: new { assignment.UserId, assignment.Role, assignment.DepartmentId }, departmentId: assignment.DepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.UserRoleAssignments.AsNoTracking().Where(a => a.Id == id)).FirstAsync(ct));
    }

    private static IQueryable<RoleAssignmentDto> Project(IQueryable<UserRoleAssignment> query) =>
        query.Select(a => new RoleAssignmentDto(
            a.Id, a.UserId, a.User.FullName, a.Role, a.DepartmentId,
            a.Department != null ? a.Department.Name : null, a.AssignedAt, a.RevokedAt));
}
