using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Bölüm Paneli: talep, kullanıcının kadro bölümünün başkanına düşer. Dekanlık bu uç noktalara erişemez.
/// Kurumsal rol sahiplerinin (bölüm başkanı, Dekanlık) ve kadro bölümü olmayanların talepleri Dekanlık'a düşer:
/// <see cref="FacultyAccountsController"/>.
/// </summary>
[Route("api/password-resets")]
public sealed class PasswordResetsController(
    AppDbContext db,
    IPasswordResetService service,
    IAccessScopeService access,
    ICurrentUser currentUser) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PasswordResetRequestDto>>> List([FromQuery] PasswordResetStatus? status, CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        var departments = profile.HeadOfDepartmentIds.ToList();
        if (departments.Count == 0)
        {
            return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
        }

        return Ok(await service.ListAsync(status, departments, ct, facultyQueue: false));
    }

    [HttpPost("{id:int}/approve")]
    public async Task<ActionResult<PasswordResetApprovalResponse>> Approve(int id, CancellationToken ct)
    {
        if (await CheckScopeAsync(id, ct) is { } denied)
        {
            return denied;
        }

        return FromResult(await service.ApproveAsync(id, currentUser.RequireUserId(), ct));
    }

    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<PasswordResetRequestDto>> Reject(int id, CancellationToken ct)
    {
        if (await CheckScopeAsync(id, ct) is { } denied)
        {
            return denied;
        }

        return FromResult(await service.RejectAsync(id, currentUser.RequireUserId(), ct));
    }

    private async Task<ActionResult?> CheckScopeAsync(int requestId, CancellationToken ct)
    {
        var request = await db.PasswordResetRequests.AsNoTracking()
            .Where(r => r.Id == requestId)
            .Select(r => new { r.User.HomeDepartmentId, r.UserId })
            .FirstOrDefaultAsync(ct);

        if (request is null)
        {
            return Failure(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        // Same split as the lists: institutional accounts, head candidates and accounts without a department go to the Dekanlık.
        if (await db.Users.Where(UserAccounts.ResetHandledByFaculty).AnyAsync(u => u.Id == request.UserId, ct))
        {
            return Failure(ServiceErrorType.Forbidden,
                "Bölüm başkanı, başkan adayı ve Dekanlık hesaplarının şifre talepleri Dekanlık tarafından işlenir.", ErrorCodes.ForbiddenScope);
        }

        return await EnsureAsync(access, Permission.ProcessPasswordResets, new AccessTarget(DepartmentId: request.HomeDepartmentId), ct);
    }
}
