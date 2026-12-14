using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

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
