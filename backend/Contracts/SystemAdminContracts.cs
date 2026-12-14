using System.ComponentModel.DataAnnotations;

namespace SelcukSDS.Api.Contracts;

/// <summary>Sistem Admini ekranındaki yönetici hesabı satırı.</summary>
public sealed record AdminAccountDto(
    int Id,
    string FullName,
    string Email,
    string PersonnelId,
    bool IsActive,
    bool MustChangePassword,
    bool IsFacultyManagement,
    bool IsSystemAdmin,
    IReadOnlyList<string> HeadOfDepartments,
    DateTime CreatedAt);

public sealed class CreateManagerRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PersonnelId { get; set; } = string.Empty;
    public string? Title { get; set; }

    /// <summary>"FacultyManagement" (Dekanlık / Müdürlük) ya da "SystemAdmin".</summary>
    public string Role { get; set; } = "FacultyManagement";
}

public sealed class SetFacultyManagementRequest
{
    public bool Enabled { get; set; }
}

public sealed record AiSettingsDto(
    string KeySource,
    string? MaskedKey,
    bool StoredKeyUnreadable,
    string Model,
    string DefaultModel,
    DateTime? UpdatedAt,
    string? UpdatedBy);

public sealed class UpdateAiSettingsRequest
{
    /// <summary>Yeni anahtar. Boş bırakılırsa mevcut anahtar korunur.</summary>
    public string? ApiKey { get; set; }

    /// <summary>true: kayıtlı anahtar silinir (yapay zekâ manuel moda düşer).</summary>
    public bool ClearKey { get; set; }

    public string? Model { get; set; }
}

public sealed record AiTestResultDto(bool Success, string Message, string Model, long? ElapsedMs);

public sealed record SystemInfoDto(
    string Environment,
    string Version,
    string DatabaseProvider,
    int AppliedMigrations,
    int PendingMigrations,
    int ActiveUsers,
    int Faculties,
    int Departments,
    int ErrorsLast7Days,
    string AiKeySource,
    DateTime ServerTimeUtc);

/// <summary>Bologna kaynak adresi (Sistem Admini). <see cref="IsDefault"/>: ekrandan adres girilmemiş, yerleşik adres kullanılıyor.</summary>
public sealed record BolognaSourceDto(string BaseUrl, string DefaultBaseUrl, bool IsDefault, DateTime? UpdatedAt, string? UpdatedBy);

public sealed class UpdateBolognaSourceRequest
{
    /// <summary>Yeni adres; boş bırakılırsa yerleşik adrese dönülür.</summary>
    public string? BaseUrl { get; set; }
}

public sealed class TestBolognaSourceRequest
{
    /// <summary>Denenecek adres; boşsa kayıtlı adres denenir.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Ders listesi okunacak program; boşsa Bologna program kimliği tanımlı ilk bölüm.</summary>
    public string? ProgramId { get; set; }
}

public sealed record BolognaSourceTestDto(bool Success, string Message, string BaseUrl, string? ProgramId, int CourseCount, long? ElapsedMs);

/// <summary>Where a department-head row's prefilled details come from.</summary>
public enum DepartmentHeadSource
{
    /// <summary>The department already has an active head account.</summary>
    HasHead,
    /// <summary>Name (and e-mail when published) read from the program's Bologna "Hakkında" page.</summary>
    Bologna,
    /// <summary>Bologna was read but does not publish the head: enter by hand.</summary>
    NotOnBologna,
    /// <summary>The department has no Bologna program id: enter by hand.</summary>
    NoProgram,
    /// <summary>Bologna could not be reached: enter by hand.</summary>
    Unavailable
}

/// <summary>One active department on the System Admin "Bölüm Başkanları" list.</summary>
public sealed record DepartmentHeadRowDto(
    int DepartmentId,
    string DepartmentName,
    string? BolognaProgramId,
    DepartmentHeadSource Source,
    string? CurrentHeadName,
    string? CurrentHeadEmail,
    string? FullName,
    string? Title,
    string? Email);

/// <summary>System Admin: opens a department head account (temporary password) and assigns it to the department.</summary>
public sealed class CreateDepartmentHeadRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir bölüm seçilmelidir.")]
    public int DepartmentId { get; set; }

    [Required(ErrorMessage = "Personel ID zorunludur.")]
    [MaxLength(20)]
    [RegularExpression(@"^[0-9A-Za-z]+$", ErrorMessage = "Personel ID yalnızca harf ve rakam içerebilir.")]
    public string PersonnelId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Title { get; set; }

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;
}
