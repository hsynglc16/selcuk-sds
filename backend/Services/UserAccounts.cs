using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services;

/// <summary>Account rules shared by the department (Bölüm Paneli) and faculty (Dekanlık Paneli) account endpoints.</summary>
public static class UserAccounts
{
    /// <summary>null when the request is valid; otherwise the error to return.</summary>
    public static Task<(ServiceErrorType Type, string Message)?> ValidateAsync(
        AppDbContext db, SaveUserRequest request, int? existingUserId, CancellationToken ct) =>
        ValidateAsync(db, request.PersonnelId, request.Email, request.HomeDepartmentId, existingUserId, ct);

    /// <param name="homeDepartmentId">null: kadro bölümü yok (yalnızca Dekanlık'ın yönettiği hesaplarda).</param>
    public static async Task<(ServiceErrorType Type, string Message)?> ValidateAsync(
        AppDbContext db, string personnelIdInput, string emailInput, int? homeDepartmentId, int? existingUserId, CancellationToken ct)
    {
        if (homeDepartmentId is not null && !await db.Departments.AnyAsync(d => d.Id == homeDepartmentId && d.IsActive, ct))
        {
            return (ServiceErrorType.Validation, "Kadro bölümü bulunamadı veya pasif.");
        }

        var email = EmailNormalizer.Normalize(emailInput);
        if (await db.Users.AnyAsync(u => u.Email == email && u.Id != existingUserId, ct))
        {
            return (ServiceErrorType.Conflict, "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten var.");
        }

        var personnelId = personnelIdInput.Trim();
        if (await db.Users.AnyAsync(u => u.PersonnelId == personnelId && u.Id != existingUserId, ct))
        {
            return (ServiceErrorType.Conflict, "Bu personel ID ile kayıtlı bir kullanıcı zaten var.");
        }

        return null;
    }

    /// <summary>
    /// Accounts a department head may not manage: active Dekanlık / Bölüm Başkanı roles and head candidates opened by the
    /// Dekanlık (otherwise an outgoing head could set the password of their replacement before the role is assigned).
    /// </summary>
    public static readonly Expression<Func<User, bool>> ProtectedFromHeads =
        u => u.IsHeadCandidate || u.RoleAssignments.Any(a => a.RevokedAt == null);

    /// <summary>
    /// Password reset requests the Dekanlık processes: institutional accounts, head candidates opened by the Dekanlık and
    /// accounts without a home department (no department head to send them to). Every other request goes to the head
    /// of the user's home department.
    /// </summary>
    public static readonly Expression<Func<User, bool>> ResetHandledByFaculty =
        u => u.HomeDepartmentId == null || u.IsHeadCandidate || u.RoleAssignments.Any(a => a.RevokedAt == null);

    /// <summary>
    /// Accounts the Dekanlık manages on its "Kurumsal Hesaplar" tab: the same set as <see cref="ResetHandledByFaculty"/>,
    /// except Sistem Admini accounts (managed by Sistem Admini; a temporary password would hand over technical rights).
    /// </summary>
    public static readonly Expression<Func<User, bool>> ManagedByFaculty =
        u => !u.IsSystemAdmin &&
             (u.HomeDepartmentId == null || u.IsHeadCandidate || u.RoleAssignments.Any(a => a.RevokedAt == null));

    /// <summary>
    /// Opens a head-candidate account with a temporary password and, when <paramref name="headOfDepartmentId"/> is given,
    /// assigns it as that department's head in the same transaction. The caller validates the request and the department.
    /// </summary>
    public static async Task<(User User, string TemporaryPassword)> CreateHeadAccountAsync(
        AppDbContext db, ITemporaryPasswordService temporaryPasswords, IAuditLogger audit, int actorId,
        SaveUserRequest request, int? headOfDepartmentId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var user = new User
        {
            PersonnelId = request.PersonnelId.Trim(),
            FullName = request.FullName.Trim(),
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Email = EmailNormalizer.Normalize(request.Email),
            HomeDepartmentId = request.HomeDepartmentId,
            IsHeadCandidate = true,
            CreatedAt = now
        };
        var temporaryPassword = temporaryPasswords.IssueTo(user, now);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.UserCreated, nameof(User), user.Id,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.HomeDepartmentId, HeadCandidate = true },
            departmentId: user.HomeDepartmentId);

        if (headOfDepartmentId is int departmentId)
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
        return (user, temporaryPassword);
    }

    public static IQueryable<UserDto> Project(IQueryable<User> query) =>
        query.Select(u => new UserDto(
            u.Id,
            u.PersonnelId,
            u.FullName,
            u.Title,
            u.Email,
            u.HomeDepartmentId,
            u.HomeDepartment != null ? u.HomeDepartment.Name : null,
            u.IsActive,
            u.MustChangePassword,
            u.CreatedAt,
            u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement),
            u.RoleAssignments
                .Where(a => a.RevokedAt == null && a.Role == OrgRole.DepartmentHead && a.DepartmentId != null)
                .Select(a => a.DepartmentId!.Value)
                .ToList(),
            u.IsHeadCandidate));
}
