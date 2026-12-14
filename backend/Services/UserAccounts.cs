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
    public static async Task<(ServiceErrorType Type, string Message)?> ValidateAsync(
        AppDbContext db, SaveUserRequest request, int? existingUserId, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == request.HomeDepartmentId && d.IsActive, ct))
        {
            return (ServiceErrorType.Validation, "Kadro bölümü bulunamadı veya pasif.");
        }

        var email = EmailNormalizer.Normalize(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email && u.Id != existingUserId, ct))
        {
            return (ServiceErrorType.Conflict, "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten var.");
        }

        var personnelId = request.PersonnelId.Trim();
        if (await db.Users.AnyAsync(u => u.PersonnelId == personnelId && u.Id != existingUserId, ct))
        {
            return (ServiceErrorType.Conflict, "Bu personel ID ile kayıtlı bir kullanıcı zaten var.");
        }

        return null;
    }

    /// <summary>The account holds an active Dekanlık or Bölüm Başkanı role: a department head may not manage it.</summary>
    public static readonly Expression<Func<User, bool>> HasInstitutionalRole =
        u => u.RoleAssignments.Any(a => a.RevokedAt == null);

    /// <summary>
    /// Password reset requests the Dekanlık processes: institutional accounts and accounts without a home department
    /// (no department head to send them to). Every other request goes to the head of the user's home department.
    /// </summary>
    public static readonly Expression<Func<User, bool>> ResetHandledByFaculty =
        u => u.HomeDepartmentId == null || u.RoleAssignments.Any(a => a.RevokedAt == null);

    /// <summary>Users holding an active Bölüm Başkanı role.</summary>
    public static IQueryable<User> DepartmentHeads(IQueryable<User> query) =>
        query.Where(u => u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.DepartmentHead));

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
                .ToList()));
}
