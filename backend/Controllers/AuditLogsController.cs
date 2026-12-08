using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

/// <summary>Salt okunur denetim kayıtları: Dekanlık tümünü, bölüm başkanı kendi bölümünün kayıtlarını görür.</summary>
[Route("api/audit-logs")]
public sealed class AuditLogsController(AppDbContext db, IAccessScopeService access) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List(
        [FromQuery] int? departmentId,
        [FromQuery] string? action,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var profile = await access.GetProfileAsync(ct);
        var query = db.AuditLogs.AsNoTracking();

        if (!profile.IsFacultyManagement)
        {
            if (profile.HeadOfDepartmentIds.Count == 0)
            {
                return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
            }

            var heads = profile.HeadOfDepartmentIds.ToList();
            query = query.Where(a => a.DepartmentId != null && heads.Contains(a.DepartmentId.Value));
        }

        if (departmentId is not null) query = query.Where(a => a.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (from is not null) query = query.Where(a => a.OccurredAt >= from);
        if (to is not null) query = query.Where(a => a.OccurredAt <= to);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditLogDto(
                a.Id, a.OccurredAt, a.ActorUserId,
                db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault(),
                a.Action, a.EntityType, a.EntityId, a.DepartmentId, a.OldValuesJson, a.NewValuesJson, a.Reason))
            .ToListAsync(ct);

        return Ok(new PagedResult<AuditLogDto>(items, page, pageSize, total));
    }
}
