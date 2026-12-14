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
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Bölüm Paneli hesap yönetimi: bölüm başkanı kadro bölümü kendi bölümü olan kullanıcıları yönetir.
/// Dekanlık bu uç noktalara erişemez; başkan hesaplarını <see cref="FacultyAccountsController"/> üzerinden yönetir.
/// </summary>
[Route("api/users")]
public sealed class UsersController(
    AppDbContext db,
    IAccessScopeService access,
    ITemporaryPasswordService temporaryPasswords,
    IAuditLogger audit,
    ICurrentUser currentUser,
    IStaffDirectory staffDirectory) : ApiControllerBase
{
    /// <summary>Prefix of personnel numbers generated for accounts opened from Bologna (no real number is published).</summary>
    public const string BolognaPersonnelPrefix = "BLG";

    /// <summary>
    /// Replaces the e-mails of a department's Bologna-created accounts with the ones on their profile in the
    /// university staff directory (selcuk.edu.tr telefon rehberi). Manually created accounts are never touched.
    /// </summary>
    [HttpPost("sync-directory-emails")]
    public async Task<ActionResult<SyncDirectoryEmailsResultDto>> SyncDirectoryEmails([FromQuery] int departmentId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: departmentId), ct) is { } denied)
        {
            return denied;
        }

        IReadOnlyDictionary<string, StaffDirectoryEntry> directory;
        try
        {
            directory = await staffDirectory.LoadAsync(ct);
        }
        catch (BolognaUnavailableException ex)
        {
            return Failure(ServiceErrorType.Upstream, ex.Message, ErrorCodes.BolognaUnavailable);
        }

        var users = await db.Users
            .Where(u => u.HomeDepartmentId == departmentId && u.PersonnelId.StartsWith(BolognaPersonnelPrefix))
            .OrderBy(u => u.FullName)
            .ToListAsync(ct);

        int updated = 0, alreadyCorrect = 0;
        var notFound = new List<string>();
        var conflicts = new List<string>();
        foreach (var user in users)
        {
            if (!directory.TryGetValue(InstructorNames.MatchKey(user.FullName), out var entry))
            {
                notFound.Add(user.FullName);
                continue;
            }

            var email = EmailNormalizer.Normalize(entry.Email);
            if (email == user.Email)
            {
                user.EmailIsPlaceholder = false;
                alreadyCorrect++;
                continue;
            }

            if (await db.Users.AnyAsync(u => u.Id != user.Id && u.Email == email, ct))
            {
                conflicts.Add(user.FullName);
                continue;
            }

            var old = new { user.Email };
            user.Email = email;
            user.EmailIsPlaceholder = false;
            audit.Record(AuditActions.UserUpdated, nameof(User), user.Id, oldValues: old,
                newValues: new { user.Email, Source = "StaffDirectory", entry.ProfileUrl }, departmentId: departmentId);
            updated++;
        }

        await db.SaveChangesAsync(ct);
        return Ok(new SyncDirectoryEmailsResultDto(updated, alreadyCorrect, notFound, conflicts));
    }

    /// <summary>Atama ekranları için aktif personel listesi (öğrenci verisi içermez).</summary>
    [HttpGet("directory")]
    public async Task<ActionResult<IReadOnlyList<UserDirectoryItemDto>>> Directory(CancellationToken ct) =>
        Ok(await db.Users.AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new UserDirectoryItemDto(
                u.Id, u.FullName, u.Title, u.Email, u.HomeDepartmentId,
                u.HomeDepartment != null ? u.HomeDepartment.Name : null))
            .ToListAsync(ct));

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> List(CancellationToken ct)
    {
        var query = await ManageableUsersAsync(ct);
        if (query is null)
        {
            return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
        }

        return Ok(await Project(query.OrderBy(u => u.FullName)).ToListAsync(ct));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserDto>> Get(int id, CancellationToken ct)
    {
        var query = await ManageableUsersAsync(ct);
        if (query is null)
        {
            return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
        }

        var dto = await Project(query.Where(u => u.Id == id)).FirstOrDefaultAsync(ct);
        return dto is null ? Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.") : Ok(dto);
    }

    [HttpPost]
    public async Task<ActionResult<CreateUserResponse>> Create([FromBody] SaveUserRequest request, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: request.HomeDepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (await ValidateAsync(request, existingUserId: null, ct) is { } invalid)
        {
            return invalid;
        }

        var user = new User
        {
            PersonnelId = request.PersonnelId.Trim(),
            FullName = request.FullName.Trim(),
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Email = EmailNormalizer.Normalize(request.Email),
            HomeDepartmentId = request.HomeDepartmentId,
            CreatedAt = DateTime.UtcNow
        };
        var temporaryPassword = temporaryPasswords.IssueTo(user, DateTime.UtcNow);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.UserCreated, nameof(User), user.Id,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.HomeDepartmentId }, departmentId: user.HomeDepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var dto = await Project(db.Users.AsNoTracking().Where(u => u.Id == user.Id)).FirstAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = user.Id },
            new CreateUserResponse(dto, temporaryPassword, user.TempPasswordExpiresAt!.Value));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UserDto>> Update(int id, [FromBody] SaveUserRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: user.HomeDepartmentId), ct) is { } deniedOld)
        {
            return deniedOld;
        }

        if (await DenyInstitutionalAsync(id, ct) is { } institutional)
        {
            return institutional;
        }

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: request.HomeDepartmentId), ct) is { } deniedNew)
        {
            return deniedNew;
        }

        if (await ValidateAsync(request, existingUserId: id, ct) is { } invalid)
        {
            return invalid;
        }

        var old = new { user.Email, user.PersonnelId, user.FullName, user.Title, user.HomeDepartmentId };
        var newEmail = EmailNormalizer.Normalize(request.Email);
        if (newEmail != user.Email) user.EmailIsPlaceholder = false;
        user.PersonnelId = request.PersonnelId.Trim();
        user.FullName = request.FullName.Trim();
        user.Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        user.Email = EmailNormalizer.Normalize(request.Email);
        user.HomeDepartmentId = request.HomeDepartmentId;
        audit.Record(AuditActions.UserUpdated, nameof(User), user.Id, oldValues: old,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.Title, user.HomeDepartmentId },
            departmentId: user.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstAsync(ct));
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<ActionResult<UserDto>> Deactivate(int id, CancellationToken ct) => await SetActiveAsync(id, false, ct);

    [HttpPost("{id:int}/activate")]
    public async Task<ActionResult<UserDto>> Activate(int id, CancellationToken ct) => await SetActiveAsync(id, true, ct);

    /// <summary>Bölüm kullanıcısını siler; ders görevlendirmesi gibi geçmişi olan hesap silinmez (pasifleştirilir).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: user.HomeDepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (await DenyInstitutionalAsync(id, ct) is { } institutional)
        {
            return institutional;
        }

        if (await UserAccounts.DeleteAsync(db, audit, user, currentUser.RequireUserId(), ct) is { } error)
        {
            return Failure(error.Type, error.Message);
        }

        return NoContent();
    }

    /// <summary>Yetkilinin doğrudan geçici şifre üretmesi (talep beklemeden).</summary>
    [HttpPost("{id:int}/reset-password")]
    public async Task<ActionResult<TemporaryPasswordResponse>> ResetPassword(int id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: user.HomeDepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (await DenyInstitutionalAsync(id, ct) is { } institutional)
        {
            return institutional;
        }

        var temporaryPassword = temporaryPasswords.IssueTo(user, DateTime.UtcNow);
        audit.Record(AuditActions.PasswordResetIssued, nameof(User), user.Id, departmentId: user.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(new TemporaryPasswordResponse(user.Id, temporaryPassword, user.TempPasswordExpiresAt!.Value));
    }

    private async Task<ActionResult<UserDto>> SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: user.HomeDepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (await DenyInstitutionalAsync(id, ct) is { } institutional)
        {
            return institutional;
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

        return Ok(await Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstAsync(ct));
    }

    private async Task<ActionResult?> ValidateAsync(SaveUserRequest request, int? existingUserId, CancellationToken ct) =>
        await UserAccounts.ValidateAsync(db, request, existingUserId, ct) is { } error
            ? Failure(error.Type, error.Message)
            : null;

    /// <summary>
    /// Bölüm başkanı başka bir kurumsal rol sahibinin hesabını (Dekanlık, bölüm başkanı) yönetemez: aksi hâlde
    /// bölümündeki bir Dekanlık hesabına geçici şifre verip hesabı ele geçirebilirdi. Bu hesaplar Dekanlık Paneli
    /// (Başkan Hesapları) ve Sistem Admini tarafından yönetilir. Kendi hesabı bu kuralın dışındadır.
    /// </summary>
    private async Task<ActionResult?> DenyInstitutionalAsync(int userId, CancellationToken ct) =>
        userId != currentUser.RequireUserId() &&
        await db.Users.Where(UserAccounts.ProtectedFromHeads).AnyAsync(u => u.Id == userId, ct)
            ? Failure(ServiceErrorType.Forbidden,
                "Bölüm başkanı, başkan adayı ve Dekanlık hesapları Bölüm Paneli'nden yönetilemez; Dekanlık Paneli veya Sistem Admini yönetir.",
                ErrorCodes.ForbiddenScope)
            : null;

    /// <summary>null: kullanıcının hesap yönetme yetkisi yok. Yalnızca bölüm başkanı (Dekanlık Bölüm Paneli'ni kullanmaz).</summary>
    private async Task<IQueryable<User>?> ManageableUsersAsync(CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        if (profile.HeadOfDepartmentIds.Count == 0)
        {
            return null;
        }

        var heads = profile.HeadOfDepartmentIds.ToList();
        return db.Users.AsNoTracking().Where(u => u.HomeDepartmentId != null && heads.Contains(u.HomeDepartmentId.Value));
    }

    private static IQueryable<UserDto> Project(IQueryable<User> query) => UserAccounts.Project(query);
}
