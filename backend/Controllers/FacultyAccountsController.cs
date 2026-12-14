using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Dekanlık Paneli: "Başkan Hesapları" ve "Şifre Talepleri" sekmeleri. Dekanlık Bölüm Paneli uç noktalarına
/// erişemediği için başkan adaylarına hesap açma, başkan hesaplarının yönetimi ve kurumsal rol sahiplerinin
/// (bölüm başkanı, Dekanlık) ile kadro bölümü olmayan hesapların şifre sıfırlama talepleri buradan yapılır.
/// </summary>
[Route("api/faculty")]
public sealed class FacultyAccountsController(
    AppDbContext db,
    IAccessScopeService access,
    ITemporaryPasswordService temporaryPasswords,
    IPasswordResetService resets,
    IAuditLogger audit,
    ICurrentUser currentUser) : ApiControllerBase
{
    private const string HeadNotFoundMessage = "Bölüm başkanı hesabı bulunamadı.";

    // ==================== BAŞKAN HESAPLARI ====================

    /// <summary>Aktif bölüm başkanı rolü olan hesaplar.</summary>
    [HttpGet("head-accounts")]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> HeadAccounts(CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageHeadAccounts, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        return Ok(await UserAccounts.Project(UserAccounts.DepartmentHeads(db.Users.AsNoTracking()).OrderBy(u => u.FullName))
            .ToListAsync(ct));
    }

    /// <summary>Başkan adayına geçici şifreli hesap açar; bölüm seçildiyse aynı işlemde bölüm başkanı atar.</summary>
    [HttpPost("head-accounts")]
    public async Task<ActionResult<CreateUserResponse>> CreateHeadAccount([FromBody] CreateHeadAccountRequest request, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageHeadAccounts, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        if (await UserAccounts.ValidateAsync(db, request, existingUserId: null, ct) is { } invalid)
        {
            return Failure(invalid.Type, invalid.Message);
        }

        if (request.HeadOfDepartmentId is int headDepartmentId)
        {
            if (!await db.Departments.AnyAsync(d => d.Id == headDepartmentId && d.IsActive, ct))
            {
                return Failure(ServiceErrorType.Validation, "Başkanlık için seçilen bölüm bulunamadı veya pasif.");
            }

            if (await db.UserRoleAssignments.AnyAsync(
                    a => a.DepartmentId == headDepartmentId && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
            {
                return Failure(ServiceErrorType.Conflict,
                    "Bu bölümün zaten aktif bir başkanı var. Hesabı başkan atamadan açın; atamayı mevcut başkanın rolünü kaldırdıktan sonra Kurumsal Roller'den yapın.");
            }
        }

        var actorId = currentUser.RequireUserId();
        var now = DateTime.UtcNow;
        var user = new User
        {
            PersonnelId = request.PersonnelId.Trim(),
            FullName = request.FullName.Trim(),
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Email = EmailNormalizer.Normalize(request.Email),
            HomeDepartmentId = request.HomeDepartmentId,
            CreatedAt = now
        };
        var temporaryPassword = temporaryPasswords.IssueTo(user, now);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.UserCreated, nameof(User), user.Id,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.HomeDepartmentId, HeadCandidate = true },
            departmentId: user.HomeDepartmentId);

        if (request.HeadOfDepartmentId is int departmentId)
        {
            var assignment = new UserRoleAssignment
            {
                UserId = user.Id,
                Role = OrgRole.DepartmentHead,
                DepartmentId = departmentId,
                AssignedById = actorId,
                AssignedAt = now
            };
            db.UserRoleAssignments.Add(assignment);
            await db.SaveChangesAsync(ct);
            audit.Record(AuditActions.OrgRoleAssigned, nameof(UserRoleAssignment), assignment.Id,
                newValues: new { assignment.UserId, assignment.Role, assignment.DepartmentId }, departmentId: departmentId);
        }

        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var dto = await UserAccounts.Project(db.Users.AsNoTracking().Where(u => u.Id == user.Id)).FirstAsync(ct);
        return Ok(new CreateUserResponse(dto, temporaryPassword, user.TempPasswordExpiresAt!.Value));
    }

    [HttpPut("head-accounts/{id:int}")]
    public async Task<ActionResult<UserDto>> UpdateHeadAccount(int id, [FromBody] SaveUserRequest request, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageHeadAccounts, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        var user = await UserAccounts.DepartmentHeads(db.Users).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, HeadNotFoundMessage);
        }

        if (await UserAccounts.ValidateAsync(db, request, existingUserId: id, ct) is { } invalid)
        {
            return Failure(invalid.Type, invalid.Message);
        }

        var old = new { user.Email, user.PersonnelId, user.FullName, user.Title, user.HomeDepartmentId };
        user.PersonnelId = request.PersonnelId.Trim();
        user.FullName = request.FullName.Trim();
        user.Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        user.Email = EmailNormalizer.Normalize(request.Email);
        user.HomeDepartmentId = request.HomeDepartmentId;
        audit.Record(AuditActions.UserUpdated, nameof(User), user.Id, oldValues: old,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.Title, user.HomeDepartmentId },
            departmentId: user.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await UserAccounts.Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstAsync(ct));
    }

    /// <summary>Başkan için doğrudan geçici şifre üretir (talep beklemeden).</summary>
    [HttpPost("head-accounts/{id:int}/reset-password")]
    public async Task<ActionResult<TemporaryPasswordResponse>> ResetHeadPassword(int id, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageHeadAccounts, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        var user = await UserAccounts.DepartmentHeads(db.Users).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, HeadNotFoundMessage);
        }

        var temporaryPassword = temporaryPasswords.IssueTo(user, DateTime.UtcNow);
        audit.Record(AuditActions.PasswordResetIssued, nameof(User), user.Id, departmentId: user.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(new TemporaryPasswordResponse(user.Id, temporaryPassword, user.TempPasswordExpiresAt!.Value));
    }

    [HttpPost("head-accounts/{id:int}/deactivate")]
    public Task<ActionResult<UserDto>> DeactivateHeadAccount(int id, CancellationToken ct) => SetHeadActiveAsync(id, false, ct);

    [HttpPost("head-accounts/{id:int}/activate")]
    public Task<ActionResult<UserDto>> ActivateHeadAccount(int id, CancellationToken ct) => SetHeadActiveAsync(id, true, ct);

    private async Task<ActionResult<UserDto>> SetHeadActiveAsync(int id, bool active, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageHeadAccounts, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        var user = await UserAccounts.DepartmentHeads(db.Users).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, HeadNotFoundMessage);
        }

        if (!active)
        {
            if (user.Id == currentUser.RequireUserId())
            {
                return Failure(ServiceErrorType.Conflict, "Kendi hesabınızı pasifleştiremezsiniz.");
            }

            var isOnlyDean =
                await db.UserRoleAssignments.AnyAsync(a => a.UserId == id && a.Role == OrgRole.FacultyManagement && a.RevokedAt == null, ct) &&
                await db.UserRoleAssignments.CountAsync(a => a.Role == OrgRole.FacultyManagement && a.RevokedAt == null && a.User.IsActive, ct) <= 1;
            if (isOnlyDean)
            {
                return Failure(ServiceErrorType.Conflict, "Sistemde en az bir aktif Dekanlık yetkilisi kalmalıdır.");
            }
        }

        if (user.IsActive != active)
        {
            user.IsActive = active;
            user.SecurityStamp = SecurityStamps.New();
            audit.Record(active ? AuditActions.UserActivated : AuditActions.UserDeactivated, nameof(User), user.Id,
                departmentId: user.HomeDepartmentId);
            await db.SaveChangesAsync(ct);
        }

        return Ok(await UserAccounts.Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstAsync(ct));
    }

    // ==================== ŞİFRE TALEPLERİ ====================

    /// <summary>Kurumsal rol sahiplerinin (bölüm başkanı, Dekanlık) ve kadro bölümü olmayanların şifre sıfırlama talepleri.</summary>
    [HttpGet("password-resets")]
    public async Task<ActionResult<IReadOnlyList<PasswordResetRequestDto>>> PasswordResets(
        [FromQuery] PasswordResetStatus? status, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ProcessInstitutionalPasswordResets, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        return Ok(await resets.ListAsync(status, departmentIds: null, ct, facultyQueue: true));
    }

    [HttpPost("password-resets/{id:int}/approve")]
    public async Task<ActionResult<PasswordResetApprovalResponse>> ApprovePasswordReset(int id, CancellationToken ct)
    {
        if (await CheckResetScopeAsync(id, ct) is { } denied)
        {
            return denied;
        }

        return FromResult(await resets.ApproveAsync(id, currentUser.RequireUserId(), ct));
    }

    [HttpPost("password-resets/{id:int}/reject")]
    public async Task<ActionResult<PasswordResetRequestDto>> RejectPasswordReset(int id, CancellationToken ct)
    {
        if (await CheckResetScopeAsync(id, ct) is { } denied)
        {
            return denied;
        }

        return FromResult(await resets.RejectAsync(id, currentUser.RequireUserId(), ct));
    }

    private async Task<ActionResult?> CheckResetScopeAsync(int requestId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ProcessInstitutionalPasswordResets, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        var userId = await db.PasswordResetRequests.AsNoTracking()
            .Where(r => r.Id == requestId)
            .Select(r => (int?)r.UserId)
            .FirstOrDefaultAsync(ct);

        if (userId is null)
        {
            return Failure(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        return await db.Users.Where(UserAccounts.ResetHandledByFaculty).AnyAsync(u => u.Id == userId, ct)
            ? null
            : Failure(ServiceErrorType.Forbidden,
                "Bu talep kullanıcının bölüm başkanı tarafından işlenir.", ErrorCodes.ForbiddenScope);
    }
}
