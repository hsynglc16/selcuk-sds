using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

// ---------- Bölümler ----------
public sealed record DepartmentDto(int Id, string Code, string Name, bool IsActive, int? HeadUserId, string? HeadFullName,
    string? BolognaProgramId, DateTime? BolognaSyncedAt);

public sealed record DepartmentRefDto(int Id, string Code, string Name);

public sealed class SaveDepartmentRequest
{
    [Required(ErrorMessage = "Bölüm kodu zorunludur.")]
    [MaxLength(20)]
    [RegularExpression(@"^[A-Za-z0-9]+$", ErrorMessage = "Bölüm kodu yalnızca harf ve rakam içerebilir.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Bölüm adı zorunludur.")]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    [MaxLength(200)]
    [RegularExpression(@"^[a-z0-9_\-]+\z", ErrorMessage = "Bologna program kimliği yalnızca küçük harf, rakam, '_' ve '-' içerebilir.")]
    public string? BolognaProgramId { get; set; }
}

// ---------- Dönemler ----------
public sealed record TermDto(
    int Id, string AcademicYear, TermSeason Season, TermStatus Status, DateOnly StartDate, DateOnly EndDate, string Label);

public sealed class CreateTermRequest
{
    [Required(ErrorMessage = "Akademik yıl zorunludur.")]
    [RegularExpression(@"^\d{4}-\d{4}$", ErrorMessage = "Akademik yıl YYYY-YYYY biçiminde olmalıdır (örn. 2026-2027).")]
    public string AcademicYear { get; set; } = string.Empty;

    public TermSeason Season { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }
}

// ---------- Kurumsal roller ----------
public sealed record RoleAssignmentDto(
    int Id, int UserId, string UserFullName, OrgRole Role, int? DepartmentId, string? DepartmentName,
    DateTime AssignedAt, DateTime? RevokedAt);

public sealed class AssignRoleRequest
{
    [Range(1, int.MaxValue)]
    public int UserId { get; set; }

    public OrgRole Role { get; set; }

    /// <summary>DepartmentHead için zorunlu; FacultyManagement için boş olmalı.</summary>
    public int? DepartmentId { get; set; }
}

// ---------- Katalog dersleri ----------
public sealed record CatalogCourseDto(
    int Id, int DepartmentId, string DepartmentName, string CourseCode, string CourseName,
    int? Semester, int? Credit, decimal? Ects, int OfferingCount,
    CourseType? CourseType, int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog,
    int? LatestOutcomeVersionNo, OutcomeSetSource? LatestOutcomeSource);

public sealed class SaveCatalogCourseRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Bölüm seçilmelidir.")]
    public int DepartmentId { get; set; }

    [Required(ErrorMessage = "Ders kodu zorunludur.")]
    [RegularExpression(@"^\s*([A-Za-z]{2,10}\s?\d{2,7}|\d{4,10})\s*$", ErrorMessage = "Ders kodu geçerli bir Bologna/ders kodu biçiminde olmalıdır (örn. BIL301 veya 3301354).")]
    public string CourseCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ders adı zorunludur.")]
    [MaxLength(200)]
    public string CourseName { get; set; } = string.Empty;

    [Range(1, 12)]
    public int? Semester { get; set; }

    [Range(0, 30)]
    public int? Credit { get; set; }

    [Range(0, 60)]
    public decimal? Ects { get; set; }
}

// ---------- Ders açılışları ve ekip ----------
public sealed record StaffMemberDto(int Id, int UserId, string FullName, string? Title, string Email, StaffRole Role, DateTime AssignedAt);

public sealed record OfferingDto(
    int Id, int CourseId, string CourseCode, string CourseName, int DepartmentId, string DepartmentName,
    int TermId, string AcademicYear, TermSeason Season, TermStatus TermStatus,
    IReadOnlyList<StaffMemberDto> Staff, int ExamCount,
    int? OutcomeSetId, int? OutcomeSetVersionNo, int? LatestOutcomeSetVersionNo);

public sealed class CreateOfferingRequest
{
    [Range(1, int.MaxValue)]
    public int CourseId { get; set; }

    [Range(1, int.MaxValue)]
    public int TermId { get; set; }
}

public sealed class AssignStaffRequest
{
    [Range(1, int.MaxValue)]
    public int UserId { get; set; }
}

// ---------- Profil ----------
public sealed record MyOfferingDto(
    int OfferingId, string CourseCode, string CourseName, int TermId, string AcademicYear,
    TermSeason Season, TermStatus TermStatus, StaffRole Role);

public sealed record MeProfileDto(
    UserInfoDto User,
    bool IsFacultyManagement,
    IReadOnlyList<DepartmentRefDto> HeadOfDepartments,
    IReadOnlyList<MyOfferingDto> Offerings);

// ---------- Denetim kaydı ----------
public sealed record AuditLogDto(
    long Id, DateTime OccurredAt, int? ActorUserId, string? ActorFullName, string Action, string EntityType,
    string EntityId, int? DepartmentId, string? OldValuesJson, string? NewValuesJson, string? Reason,
    int? OfferingId = null, string? CourseLabel = null);

/// <summary>Filter choices for the audit log screen, limited to the caller's scope.</summary>
public sealed record AuditLogFilterOptionsDto(
    IReadOnlyList<AuditLogOptionDto> Users,
    IReadOnlyList<AuditLogOptionDto> Courses,
    string Scope);

public sealed record AuditLogOptionDto(int Id, string Label);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Bologna sitesinin kullanımdaki adresi (Sistem Admini ayarı).</summary>
public sealed record BolognaSourceInfoDto(string BaseUrl);
