# Alt Proje 1A — Organizasyon ve Yetki Modeli (Backend) Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove the 3-role / single-instructor model. Replace it with Faculty → Department → Term → CourseOffering → Staff (Responsible/Assistant), organizational roles (Dekanlık / Bölüm Başkanı), a single access-rule engine, an audit log and random temporary passwords. The existing exam wizard must keep working.

**Architecture:**
- All permission decisions go through the pure function `AccessRules.IsAllowed(profile, permission, target)`.
- `AccessScopeService` builds the profile from the DB.
- A global `ScopeAuthorizationFilter` protects every action with an `examId`/`offeringId` route value **fail-closed**:
  - GET → `ViewOffering`
  - write → `EditExam`, unless the action has a `[ScopePermission]` attribute
- Faculty-wide management endpoints use the `FacultyManagement` policy (`fm` claim in the JWT).
- The JWT is invalidated via `SecurityStamp`.

**Tech Stack:** ASP.NET Core 8, EF Core 8 (Npgsql + InMemory for tests), BCrypt, xUnit. **No new packages.**

**Spec:** `docs/superpowers/specs/2026-12-08-sds-v2-system-design.md` (Bölüm B)

**Notlar:**
- Repo git değildir. Kullanıcı istemedikçe commit yapılmaz; her görevin sonunda commit yerine bir **checkpoint** (test çalıştırma) adımı vardır.
- Görev 3–10 bir "şema geçişi"dir. Bu aralıkta backend derlenmez; Görev 10'un sonunda build yeşile döner. Eski testler Görev 11'de, yeni testler Görev 12–16'da güncellenir. Saf mantık (Görev 1–2) TDD ile yazılır.
- Bu plan bittiğinde frontend yeni API ile uyumsuzdur. Hemen ardından **Plan 1B (frontend)** uygulanır.
- Başlangıç ölçümü (2026-12-08): backend 118 test ✓, frontend 50 test ✓.

---

## Dosya Haritası

| Dosya | Durum | Sorumluluk |
|---|---|---|
| `backend/Domain/Enums.cs` | Değiştir | `UserRole` kalkar; `OrgRole`, `StaffRole`, `TermSeason`, `TermStatus` eklenir |
| `backend/Domain/Entities/{Faculty,Department,AcademicTerm,UserRoleAssignment,CourseOffering,OfferingStaff,AuditLog}.cs` | Yeni | Organizasyon varlıkları |
| `backend/Domain/Entities/{User,Course,Exam}.cs` | Değiştir | Yeni ilişkiler |
| `backend/Data/Configurations/OrganizationConfigurations.cs` | Yeni | Yeni varlıkların EF yapılandırması |
| `backend/Data/Configurations/EntityConfigurations.cs` | Değiştir | User/Course/Exam yapılandırması |
| `backend/Data/AppDbContext.cs`, `DbContextExtensions.cs` | Değiştir/Yeni | DbSet'ler, transaction yardımcısı |
| `backend/Data/DbSeeder.cs`, `DatabaseInitializer.cs`, `SeedOptions.cs` | Değiştir/Yeni | Demo/production seed |
| `backend/Data/Migrations/*` | Sil + yeniden üret | Tek `InitialCreate` |
| `backend/Services/Access/{Permission,AccessRules,AccessScopeService,ScopeAuthorizationFilter}.cs` | Yeni | Yetki motoru |
| `backend/Services/Audit/{AuditLogger,AuditActions}.cs` | Yeni | Denetim kaydı |
| `backend/Services/TemporaryPasswordService.cs` | Yeni | Geçici şifre |
| `backend/Services/ExamProjections.cs` | Yeni | Ortak `ExamSummaryDto` projeksiyonu |
| `backend/Services/{AuthService,PasswordResetService,JwtTokenService,ScoringService}.cs` | Değiştir | Yeni model |
| `backend/Common/{Security,CurrentUser,PasswordRules,ServiceResult,ApiControllerBase,PasswordChangeRequiredFilter,SecurityStamps,ErrorCodes,AcademicYearFormat,TermLabels}.cs` | Değiştir/Yeni | Ortak altyapı |
| `backend/Contracts/{OrganizationContracts,AuthContracts,AdminContracts,CourseContracts,ExamContracts}.cs` | Yeni/Değiştir | DTO'lar |
| `backend/Controllers/{Departments,Terms,RoleAssignments,CatalogCourses,Offerings,AuditLogs,Me}Controller.cs` | Yeni | Yeni uçlar |
| `backend/Controllers/{Users,PasswordResets,Exam,Auth,GradingRules,OpticalSettings}Controller.cs` | Değiştir | Yeni yetki modeli |
| `backend/Controllers/CoursesController.cs` | Sil | Yerini Catalog + Offerings alır |
| `backend/Program.cs`, `appsettings*.json` | Değiştir | DI, filtreler, politika, seed ayarları |
| `backend.tests/TestSupport/{TestDb,FakeCurrentUser,OrgFixture,FilterHarness}.cs` | Yeni | Test altyapısı |
| `backend.tests/*Tests.cs` | Yeni/Değiştir | Testler |

---

### Task 1: Yeni enum'lar, `Permission` ve saf `AccessRules`

**Files:**
- Modify: `backend/Domain/Enums.cs` (yalnızca ekleme; `UserRole` henüz kalır)
- Create: `backend/Services/Access/Permission.cs`
- Create: `backend/Services/Access/AccessRules.cs`
- Test: `backend.tests/AccessRulesTests.cs`

- [x] **Step 1: Enum'ları ekle.** `backend/Domain/Enums.cs` sonuna ekle:

```csharp
public enum OrgRole
{
    FacultyManagement,
    DepartmentHead
}

public enum StaffRole
{
    Responsible,
    Assistant
}

public enum TermSeason
{
    Fall,
    Spring,
    Summer
}

public enum TermStatus
{
    Draft,
    Active,
    Closed,
    Archived
}
```

- [x] **Step 2: `Permission.cs` oluştur.**

```csharp
namespace SelcukSDS.Api.Services.Access;

/// <summary>One value per row of the permission matrix in the spec (B.3).</summary>
public enum Permission
{
    ManageTerms,
    ManageDepartments,
    AssignDepartmentHead,
    ManageFacultyManagement,
    ManageFacultySettings,
    ManageUsers,
    ProcessPasswordResets,
    ManageCatalogCourses,
    ViewAuditLog,
    CreateOffering,
    AssignResponsible,
    AssignAssistant,
    ViewOffering,
    EditExam,
    CorrectScoreInClosedTerm
}
```

- [x] **Step 3: Failing test yaz.** `backend.tests/AccessRulesTests.cs`:

```csharp
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Tests;

public class AccessRulesTests
{
    private const int Bm = 1;
    private const int Eem = 2;
    private const int Off = 10;

    private static readonly IReadOnlyDictionary<string, AccessProfile> Profiles = new Dictionary<string, AccessProfile>
    {
        ["dean"] = new(1, true, new HashSet<int>(), new Dictionary<int, StaffRole>()),
        ["headBm"] = new(2, false, new HashSet<int> { Bm }, new Dictionary<int, StaffRole>()),
        ["resp"] = new(3, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible }),
        ["asst"] = new(4, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Assistant }),
        ["headAndResp"] = new(5, false, new HashSet<int> { Bm }, new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible }),
        ["outsider"] = new(6, false, new HashSet<int>(), new Dictionary<int, StaffRole>()),
    };

    [Theory]
    // Faculty-only permissions
    [InlineData("dean", Permission.ManageTerms, true)]
    [InlineData("headBm", Permission.ManageTerms, false)]
    [InlineData("resp", Permission.ManageDepartments, false)]
    [InlineData("dean", Permission.AssignDepartmentHead, true)]
    [InlineData("headBm", Permission.AssignDepartmentHead, false)]
    [InlineData("dean", Permission.ManageFacultyManagement, true)]
    [InlineData("dean", Permission.ManageFacultySettings, true)]
    [InlineData("headBm", Permission.ManageFacultySettings, false)]
    [InlineData("asst", Permission.ManageFacultySettings, false)]
    // Department-scoped permissions (target = BM)
    [InlineData("dean", Permission.ManageUsers, true)]
    [InlineData("headBm", Permission.ManageUsers, true)]
    [InlineData("resp", Permission.ManageUsers, false)]
    [InlineData("headBm", Permission.ProcessPasswordResets, true)]
    [InlineData("asst", Permission.ProcessPasswordResets, false)]
    [InlineData("headBm", Permission.ManageCatalogCourses, true)]
    [InlineData("headBm", Permission.ViewAuditLog, true)]
    [InlineData("outsider", Permission.ViewAuditLog, false)]
    public void Organisational_permissions_follow_matrix(string who, Permission permission, bool expected)
    {
        var target = new AccessTarget(DepartmentId: Bm);
        Assert.Equal(expected, AccessRules.IsAllowed(Profiles[who], permission, target));
    }

    [Fact]
    public void DepartmentHead_has_no_rights_on_other_department()
    {
        var target = new AccessTarget(DepartmentId: Eem, OfferingId: 99, TermStatus: TermStatus.Active);
        var head = Profiles["headBm"];
        Assert.False(AccessRules.IsAllowed(head, Permission.ManageUsers, target));
        Assert.False(AccessRules.IsAllowed(head, Permission.ViewOffering, target));
        Assert.False(AccessRules.IsAllowed(head, Permission.AssignResponsible, target));
    }

    [Theory]
    [InlineData("dean", Permission.ViewOffering, TermStatus.Active, true)]
    [InlineData("headBm", Permission.ViewOffering, TermStatus.Archived, true)]
    [InlineData("asst", Permission.ViewOffering, TermStatus.Archived, true)]
    [InlineData("outsider", Permission.ViewOffering, TermStatus.Active, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("asst", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("dean", Permission.EditExam, TermStatus.Active, false)]
    [InlineData("headBm", Permission.EditExam, TermStatus.Active, false)]
    [InlineData("headAndResp", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("resp", Permission.EditExam, TermStatus.Draft, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Closed, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Archived, false)]
    [InlineData("resp", Permission.CorrectScoreInClosedTerm, TermStatus.Closed, true)]
    [InlineData("asst", Permission.CorrectScoreInClosedTerm, TermStatus.Closed, false)]
    [InlineData("resp", Permission.CorrectScoreInClosedTerm, TermStatus.Archived, false)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Active, true)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Draft, true)]
    [InlineData("asst", Permission.AssignAssistant, TermStatus.Active, false)]
    [InlineData("headBm", Permission.AssignAssistant, TermStatus.Active, false)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Closed, false)]
    [InlineData("headBm", Permission.AssignResponsible, TermStatus.Active, true)]
    [InlineData("dean", Permission.AssignResponsible, TermStatus.Draft, true)]
    [InlineData("resp", Permission.AssignResponsible, TermStatus.Active, false)]
    [InlineData("headBm", Permission.AssignResponsible, TermStatus.Archived, false)]
    [InlineData("headBm", Permission.CreateOffering, TermStatus.Active, true)]
    [InlineData("headBm", Permission.CreateOffering, TermStatus.Closed, false)]
    public void Offering_permissions_follow_matrix_and_term_status(string who, Permission permission, TermStatus status, bool expected)
    {
        var target = new AccessTarget(DepartmentId: Bm, OfferingId: Off, TermStatus: status);
        Assert.Equal(expected, AccessRules.IsAllowed(Profiles[who], permission, target));
    }

    [Fact]
    public void IsBlockedOnlyByTerm_distinguishes_term_lock_from_missing_role()
    {
        var archived = new AccessTarget(Bm, Off, TermStatus.Archived);
        Assert.True(AccessRules.IsBlockedOnlyByTerm(Profiles["resp"], Permission.EditExam, archived));
        Assert.False(AccessRules.IsBlockedOnlyByTerm(Profiles["outsider"], Permission.EditExam, archived));
        Assert.False(AccessRules.IsBlockedOnlyByTerm(Profiles["resp"], Permission.EditExam, archived with { TermStatus = TermStatus.Active }));
    }
}
```

- [x] **Step 4: Testin başarısız olduğunu doğrula.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter AccessRulesTests`
Expected: Derleme hatası, çünkü `AccessProfile`, `AccessTarget` ve `AccessRules` henüz tanımlı değil.

- [x] **Step 5: `AccessRules.cs` yaz.**

```csharp
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Everything the rules need to know about the caller.</summary>
public sealed record AccessProfile(
    int UserId,
    bool IsFacultyManagement,
    IReadOnlySet<int> HeadOfDepartmentIds,
    IReadOnlyDictionary<int, StaffRole> OfferingRoles);

/// <summary>What the caller wants to act on. Unused parts stay null.</summary>
public sealed record AccessTarget(int? DepartmentId = null, int? OfferingId = null, TermStatus? TermStatus = null);

/// <summary>Pure implementation of the permission matrix (spec B.3). No I/O.</summary>
public static class AccessRules
{
    public static bool IsAllowed(AccessProfile profile, Permission permission, AccessTarget target)
    {
        var faculty = profile.IsFacultyManagement;
        var headOfTarget = target.DepartmentId is int departmentId && profile.HeadOfDepartmentIds.Contains(departmentId);
        StaffRole? staff = target.OfferingId is int offeringId && profile.OfferingRoles.TryGetValue(offeringId, out var role)
            ? role
            : null;
        var termWritable = target.TermStatus is TermStatus.Draft or TermStatus.Active;

        return permission switch
        {
            Permission.ManageTerms or
            Permission.ManageDepartments or
            Permission.AssignDepartmentHead or
            Permission.ManageFacultyManagement or
            Permission.ManageFacultySettings => faculty,

            Permission.ManageUsers or
            Permission.ProcessPasswordResets or
            Permission.ManageCatalogCourses or
            Permission.ViewAuditLog => faculty || headOfTarget,

            Permission.CreateOffering or
            Permission.AssignResponsible => (faculty || headOfTarget) && termWritable,

            Permission.AssignAssistant => staff == StaffRole.Responsible && termWritable,

            Permission.ViewOffering => faculty || headOfTarget || staff is not null,

            Permission.EditExam => staff is not null && target.TermStatus == TermStatus.Active,

            Permission.CorrectScoreInClosedTerm => staff == StaffRole.Responsible && target.TermStatus == TermStatus.Closed,

            _ => false
        };
    }

    /// <summary>True when the caller would be allowed if the term were Active (→ 409 TERM_LOCKED instead of 403).</summary>
    public static bool IsBlockedOnlyByTerm(AccessProfile profile, Permission permission, AccessTarget target) =>
        target.TermStatus is not null &&
        !IsAllowed(profile, permission, target) &&
        IsAllowed(profile, permission, target with { TermStatus = TermStatus.Active });
}
```

- [x] **Step 6: Testin geçtiğini doğrula.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter AccessRulesTests`
Expected: PASS. Tüm satırlar geçer.

- [x] **Step 7: Checkpoint.** `dotnet test SelcukSDS.sln` çalıştır. Beklenen: 118 eski test ve yeni testlerin hepsi PASS.

---

### Task 2: `SecurityStamps` ve `TemporaryPasswordService`

**Files:**
- Create: `backend/Common/SecurityStamps.cs`
- Modify: `backend/Domain/Entities/User.cs` (iki özellik ekle)
- Create: `backend/Services/TemporaryPasswordService.cs`
- Test: `backend.tests/TemporaryPasswordServiceTests.cs`

- [x] **Step 1: `SecurityStamps.cs`**

```csharp
namespace SelcukSDS.Api.Common;

public static class SecurityStamps
{
    public static string New() => Guid.NewGuid().ToString("N");
}
```

- [x] **Step 2: `User.cs`'e ekle.** `MustChangePassword` özelliğinin altına:

```csharp
    /// <summary>Geçici şifrenin son geçerlilik anı (UTC). Kalıcı şifrede null.</summary>
    public DateTime? TempPasswordExpiresAt { get; set; }

    /// <summary>Rol, şifre veya hesap durumu değiştiğinde yenilenir; JWT'deki "stamp" ile karşılaştırılır.</summary>
    public string SecurityStamp { get; set; } = SelcukSDS.Api.Common.SecurityStamps.New();
```

- [x] **Step 3: Failing test.** `backend.tests/TemporaryPasswordServiceTests.cs`:

```csharp
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class TemporaryPasswordServiceTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    [Fact]
    public void Generate_returns_policy_compliant_unique_passwords()
    {
        var service = new TemporaryPasswordService(_hasher);
        var passwords = Enumerable.Range(0, 200).Select(_ => service.Generate()).ToList();

        Assert.Equal(passwords.Count, passwords.Distinct().Count());
        Assert.All(passwords, p =>
        {
            Assert.Equal(TemporaryPasswordService.Length, p.Length);
            Assert.Null(PasswordRules.Validate(p));
            Assert.Contains(p, char.IsUpper);
            Assert.Contains(p, char.IsLower);
            Assert.Contains(p, char.IsDigit);
            Assert.DoesNotContain(p, c => "0O1lI".Contains(c));
        });
    }

    [Fact]
    public void IssueTo_stores_only_hash_sets_flags_expiry_and_new_stamp()
    {
        var service = new TemporaryPasswordService(_hasher);
        var user = new User { Email = "a@selcuk.edu.tr", PasswordHash = "old" };
        var oldStamp = user.SecurityStamp;
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

        var plain = service.IssueTo(user, now);

        Assert.NotEqual(plain, user.PasswordHash);
        Assert.True(_hasher.Verify(plain, user.PasswordHash));
        Assert.True(user.MustChangePassword);
        Assert.Equal(now.AddHours(72), user.TempPasswordExpiresAt);
        Assert.NotEqual(oldStamp, user.SecurityStamp);
    }
}
```

- [x] **Step 4: Testin başarısız olduğunu doğrula.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter TemporaryPasswordServiceTests`
Expected: Derleme hatası, çünkü `TemporaryPasswordService` tanımlı değil.

- [x] **Step 5: `TemporaryPasswordService.cs`**

```csharp
using System.Security.Cryptography;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public interface ITemporaryPasswordService
{
    string Generate();

    /// <summary>Sets a fresh temporary password on <paramref name="user"/> and returns the plain text exactly once.</summary>
    string IssueTo(User user, DateTime nowUtc);
}

public sealed class TemporaryPasswordService(IPasswordHasher hasher) : ITemporaryPasswordService
{
    public const int Length = 12;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);

    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%*?";
    private const string All = Upper + Lower + Digits + Symbols;

    public string Generate()
    {
        var chars = new char[Length];
        chars[0] = Pick(Upper);
        chars[1] = Pick(Lower);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < Length; i++)
        {
            chars[i] = Pick(All);
        }

        for (var i = Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    public string IssueTo(User user, DateTime nowUtc)
    {
        var password = Generate();
        user.PasswordHash = hasher.Hash(password);
        user.MustChangePassword = true;
        user.TempPasswordExpiresAt = nowUtc.Add(Lifetime);
        user.SecurityStamp = SecurityStamps.New();
        return password;
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
```

- [x] **Step 6: Testin geçtiğini doğrula.** Aynı komut. Expected: PASS.
- [x] **Step 7: Checkpoint.** `dotnet test SelcukSDS.sln`. Beklenen: tüm testler PASS.

---

### Task 3: Domain modeli (şema geçişi başlar; build kırmızı)

**Files:**
- Modify: `backend/Domain/Enums.cs`, `backend/Domain/Entities/User.cs`, `Course.cs`, `Exam.cs`
- Create: `backend/Domain/Entities/Faculty.cs`, `Department.cs`, `AcademicTerm.cs`, `UserRoleAssignment.cs`, `CourseOffering.cs`, `OfferingStaff.cs`, `AuditLog.cs`

- [x] **Step 1: `UserRole` enum'unu sil.** `Enums.cs` dosyasından `public enum UserRole { ... }` bloğunu ve XML yorumlarını kaldır.

- [x] **Step 2: Yeni varlıklar.**

`Faculty.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class Faculty
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public ICollection<Department> Departments { get; set; } = new List<Department>();
}
```

`Department.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class Department
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public Faculty Faculty { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}
```

`AcademicTerm.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class AcademicTerm
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public Faculty Faculty { get; set; } = null!;

    /// <summary>Örn. 2026-2027</summary>
    public string AcademicYear { get; set; } = string.Empty;

    public TermSeason Season { get; set; }
    public TermStatus Status { get; set; } = TermStatus.Draft;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}
```

`UserRoleAssignment.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Kurumsal rol: FacultyManagement → FacultyId dolu; DepartmentHead → DepartmentId dolu.</summary>
public class UserRoleAssignment
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public OrgRole Role { get; set; }
    public int? FacultyId { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public int AssignedById { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    public int? RevokedById { get; set; }
}
```

`CourseOffering.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Bir katalog dersinin belirli bir dönemdeki açılışı.</summary>
public class CourseOffering
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int TermId { get; set; }
    public AcademicTerm Term { get; set; } = null!;
    public ICollection<OfferingStaff> Staff { get; set; } = new List<OfferingStaff>();
    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
}
```

`OfferingStaff.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class OfferingStaff
{
    public int Id { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public StaffRole Role { get; set; }
    public int AssignedById { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    public int? RevokedById { get; set; }
}
```

`AuditLog.cs`:
```csharp
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Yalnızca eklenir; güncellenmez ve silinmez.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public int? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;

    /// <summary>Bölüm başkanının kendi bölüm kayıtlarını filtreleyebilmesi için.</summary>
    public int? DepartmentId { get; set; }

    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public string? Reason { get; set; }
}
```

- [x] **Step 3: `User.cs` dosyasını tümüyle değiştir.**

```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class User
{
    public int Id { get; set; }

    public string PersonnelId { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    /// <summary>Örn. "Dr. Öğr. Üyesi"</summary>
    public string? Title { get; set; }

    /// <summary>Küçük harfe normalize edilmiş e-posta adresi.</summary>
    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Kadro bölümü. Yalnızca hesap yönetimi ve şifre talebinin yönlendirilmesi içindir; veri erişimi vermez.</summary>
    public int? HomeDepartmentId { get; set; }

    public Department? HomeDepartment { get; set; }

    /// <summary>true ise kullanıcı şifresini değiştirmeden hiçbir sayfaya erişemez.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Geçici şifrenin son geçerlilik anı (UTC). Kalıcı şifrede null.</summary>
    public DateTime? TempPasswordExpiresAt { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Rol, şifre veya hesap durumu değiştiğinde yenilenir; JWT'deki "stamp" ile karşılaştırılır.</summary>
    public string SecurityStamp { get; set; } = SelcukSDS.Api.Common.SecurityStamps.New();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<UserRoleAssignment> RoleAssignments { get; set; } = new List<UserRoleAssignment>();

    public ICollection<OfferingStaff> StaffAssignments { get; set; } = new List<OfferingStaff>();

    public ICollection<PasswordResetRequest> PasswordResetRequests { get; set; } = new List<PasswordResetRequest>();
}
```

- [x] **Step 4: `Course.cs` dosyasını tümüyle değiştir.**

```csharp
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Bölüm kataloğundaki ders (Bologna). Dönemlik açılışı <see cref="CourseOffering"/>'dir.</summary>
public class Course
{
    public int Id { get; set; }

    public int DepartmentId { get; set; }

    public Department Department { get; set; } = null!;

    /// <summary>Örn. BIL301</summary>
    public string CourseCode { get; set; } = string.Empty;

    /// <summary>Örn. Veri Yapıları ve Algoritmalar</summary>
    public string CourseName { get; set; } = string.Empty;

    /// <summary>Yarıyıl (1..12).</summary>
    public int? Semester { get; set; }

    public int? Credit { get; set; }

    public decimal? Ects { get; set; }

    public ICollection<CourseOffering> Offerings { get; set; } = new List<CourseOffering>();

    public ICollection<LearningOutcome> LearningOutcomes { get; set; } = new List<LearningOutcome>();
}
```

- [x] **Step 5: `Exam.cs` dosyasında** şu iki satırı:

```csharp
    public int CourseId { get; set; }

    public Course Course { get; set; } = null!;
```
şunlarla değiştir:
```csharp
    public int OfferingId { get; set; }

    public CourseOffering Offering { get; set; } = null!;
```

- [x] **Step 6:** Bu görevde build çalıştırılmaz; derleme Görev 10'da yeşile döner.

---

### Task 4: EF yapılandırması, DbContext ve migration sıfırlama hazırlığı

**Files:**
- Create: `backend/Data/Configurations/OrganizationConfigurations.cs`
- Modify: `backend/Data/Configurations/EntityConfigurations.cs` (User, Course ve Exam yapılandırmaları)
- Modify: `backend/Data/AppDbContext.cs`
- Create: `backend/Data/DbContextExtensions.cs`
- Delete: `backend/Data/Migrations/*` (3 dosya)

- [x] **Step 1: `OrganizationConfigurations.cs`**

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class FacultyConfiguration : IEntityTypeConfiguration<Faculty>
{
    public void Configure(EntityTypeBuilder<Faculty> b)
    {
        b.ToTable("Faculties");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.ToTable("Departments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasOne(x => x.Faculty).WithMany(f => f.Departments).HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.FacultyId, x.Code }).IsUnique();
    }
}

public sealed class AcademicTermConfiguration : IEntityTypeConfiguration<AcademicTerm>
{
    public void Configure(EntityTypeBuilder<AcademicTerm> b)
    {
        b.ToTable("AcademicTerms", t => t.HasCheckConstraint("CK_AcademicTerms_Dates", "\"EndDate\" > \"StartDate\""));
        b.HasKey(x => x.Id);
        b.Property(x => x.AcademicYear).HasMaxLength(9).IsRequired();
        b.Property(x => x.Season).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.FacultyId, x.AcademicYear, x.Season }).IsUnique();
    }
}

public sealed class UserRoleAssignmentConfiguration : IEntityTypeConfiguration<UserRoleAssignment>
{
    public void Configure(EntityTypeBuilder<UserRoleAssignment> b)
    {
        b.ToTable("UserRoleAssignments", t => t.HasCheckConstraint(
            "CK_UserRoleAssignments_Scope",
            "(\"Role\" = 'FacultyManagement' AND \"FacultyId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR " +
            "(\"Role\" = 'DepartmentHead' AND \"DepartmentId\" IS NOT NULL AND \"FacultyId\" IS NULL)"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.HasOne(x => x.User).WithMany(u => u.RoleAssignments).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Faculty>().WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.DepartmentId).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL AND \"Role\" = 'DepartmentHead'")
            .HasDatabaseName("UX_UserRoleAssignments_ActiveDepartmentHead");
        b.HasIndex(x => new { x.UserId, x.RevokedAt });
    }
}

public sealed class CourseOfferingConfiguration : IEntityTypeConfiguration<CourseOffering>
{
    public void Configure(EntityTypeBuilder<CourseOffering> b)
    {
        b.ToTable("CourseOfferings");
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Course).WithMany(c => c.Offerings).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Term).WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CourseId, x.TermId }).IsUnique();
    }
}

public sealed class OfferingStaffConfiguration : IEntityTypeConfiguration<OfferingStaff>
{
    public void Configure(EntityTypeBuilder<OfferingStaff> b)
    {
        b.ToTable("OfferingStaff");
        b.HasKey(x => x.Id);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasOne(x => x.Offering).WithMany(o => o.Staff).HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.User).WithMany(u => u.StaffAssignments).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.OfferingId, x.UserId }).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL")
            .HasDatabaseName("UX_OfferingStaff_ActiveMember");
        b.HasIndex(x => new { x.UserId, x.RevokedAt });
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(60).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(60).IsRequired();
        b.Property(x => x.OldValuesJson).HasColumnType("jsonb");
        b.Property(x => x.NewValuesJson).HasColumnType("jsonb");
        b.Property(x => x.Reason).HasMaxLength(1000);
        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => new { x.DepartmentId, x.OccurredAt });
    }
}
```

- [x] **Step 2: `EntityConfigurations.cs` — `UserConfiguration.Configure` gövdesini değiştir:**

```csharp
        b.ToTable("Users");
        b.HasKey(x => x.Id);

        b.Property(x => x.PersonnelId).HasMaxLength(20).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Title).HasMaxLength(100);
        b.Property(x => x.Email).HasMaxLength(150).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.SecurityStamp).HasMaxLength(64).IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasOne(x => x.HomeDepartment).WithMany().HasForeignKey(x => x.HomeDepartmentId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.PersonnelId).IsUnique();
```

- [x] **Step 3: `CourseConfiguration.Configure` gövdesini değiştir:**

```csharp
        b.ToTable("Courses");
        b.HasKey(x => x.Id);

        b.Property(x => x.CourseCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.CourseName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Ects).HasPrecision(4, 1);

        b.HasOne(x => x.Department)
            .WithMany(d => d.Courses)
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.DepartmentId, x.CourseCode }).IsUnique();
```

- [x] **Step 4: `ExamConfiguration` içindeki** `HasOne(x => x.Course)...` bloğunu ve `HasIndex(x => new { x.CourseId, x.ExamType })` satırını şunlarla değiştir:

```csharp
        b.HasOne(x => x.Offering)
            .WithMany(o => o.Exams)
            .HasForeignKey(x => x.OfferingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir ders açılışının her sınav türünden yalnızca bir kaydı olabilir.
        b.HasIndex(x => new { x.OfferingId, x.ExamType }).IsUnique();
```

- [x] **Step 5: `AppDbContext.cs`** — mevcut DbSet'lerin altına ekle:

```csharp
    public DbSet<Faculty> Faculties => Set<Faculty>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
    public DbSet<CourseOffering> CourseOfferings => Set<CourseOffering>();
    public DbSet<OfferingStaff> OfferingStaff => Set<OfferingStaff>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
```

- [x] **Step 6: `DbContextExtensions.cs`**

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SelcukSDS.Api.Data;

public static class DbContextExtensions
{
    /// <summary>Relational sağlayıcıda transaction açar; InMemory'de (testler) null döner.</summary>
    public static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(this AppDbContext db, CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
}
```

- [x] **Step 7: Eski migration'ları sil.** Şu dosyalar silinir:
  - `backend/Data/Migrations/20261026011938_InitialCreate.cs`
  - `backend/Data/Migrations/20261026011938_InitialCreate.Designer.cs`
  - `backend/Data/Migrations/AppDbContextModelSnapshot.cs`

  Yeni migration Görev 10'da üretilecek.

---

### Task 5: Ortak altyapı (claim'ler, hata kodları, CurrentUser, ServiceResult)

**Files:**
- Modify: `backend/Common/Security.cs`, `CurrentUser.cs`, `PasswordRules.cs`, `ServiceResult.cs`, `ApiControllerBase.cs`, `PasswordChangeRequiredFilter.cs`
- Create: `backend/Common/ErrorCodes.cs`, `AcademicYearFormat.cs`, `TermLabels.cs`

- [x] **Step 1: `Security.cs` dosyasını tümüyle değiştir.**

```csharp
namespace SelcukSDS.Api.Common;

/// <summary>JWT içinde kullanılan kısa claim adları (inbound claim eşlemesi kapalıdır).</summary>
public static class AppClaimTypes
{
    public const string UserId = "sub";
    public const string Name = "name";
    public const string Email = "email";
    public const string PersonnelId = "personnel_id";
    public const string MustChangePassword = "must_change_password";
    public const string SecurityStamp = "stamp";

    /// <summary>"true" ise kullanıcı Dekanlık rolündedir.</summary>
    public const string FacultyManagement = "fm";
}

public static class Policies
{
    /// <summary>Yalnızca Dekanlık: dönem, bölüm, kurumsal rol ve fakülte ayarları.</summary>
    public const string FacultyManagement = "FacultyManagement";
}
```

- [x] **Step 2: `CurrentUser.cs` dosyasını tümüyle değiştir.**

```csharp
using System.Security.Claims;

namespace SelcukSDS.Api.Common;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    int? UserId { get; }
    int RequireUserId();
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public int? UserId =>
        int.TryParse(Principal?.FindFirstValue(AppClaimTypes.UserId), out var id) ? id : null;

    public int RequireUserId() =>
        UserId ?? throw new InvalidOperationException("Kimliği doğrulanmış kullanıcı bulunamadı.");
}
```

- [x] **Step 3: `ErrorCodes.cs`**

```csharp
namespace SelcukSDS.Api.Common;

/// <summary>ProblemDetails "code" uzantısında dönen makine-okur hata kodları.</summary>
public static class ErrorCodes
{
    public const string ForbiddenScope = "FORBIDDEN_SCOPE";
    public const string TermLocked = "TERM_LOCKED";
    public const string TempPasswordExpired = "TEMP_PASSWORD_EXPIRED";
    public const string ReasonRequired = "REASON_REQUIRED";
    public const string SessionStale = "SESSION_STALE";
    public const string UserInactive = "USER_INACTIVE";
    public const string PasswordChangeRequired = "PASSWORD_CHANGE_REQUIRED";
}
```

- [x] **Step 4: `ServiceResult.cs`** — `ServiceResult<T>` sınıfını değiştir. Kurucu, `Code` özelliği ve `Fail` metodu güncellenir; enum aynı kalır:

```csharp
public sealed class ServiceResult<T>
{
    private ServiceResult(T? value, ServiceErrorType? errorType, string? error, string? code)
    {
        Value = value;
        ErrorType = errorType;
        Error = error;
        Code = code;
    }

    public T? Value { get; }
    public ServiceErrorType? ErrorType { get; }
    public string? Error { get; }
    public string? Code { get; }
    public bool IsSuccess => ErrorType is null;

    public static ServiceResult<T> Ok(T value) => new(value, null, null, null);

    public static ServiceResult<T> Fail(ServiceErrorType type, string message, string? code = null) => new(default, type, message, code);
}
```

- [x] **Step 5: `ApiControllerBase.cs` dosyasını tümüyle değiştir.**

```csharp
using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Common;

[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected const string NoPermissionMessage = "Bu işlem için yetkiniz yok.";
    protected const string TermLockedMessage = "Dönemin durumu bu işleme izin vermiyor.";

    protected ActionResult Failure(ServiceErrorType type, string message, string? code = null)
    {
        var (status, title) = type switch
        {
            ServiceErrorType.Validation => (StatusCodes.Status400BadRequest, "Geçersiz istek"),
            ServiceErrorType.NotFound => (StatusCodes.Status404NotFound, "Kayıt bulunamadı"),
            ServiceErrorType.Conflict => (StatusCodes.Status409Conflict, "Çakışma"),
            ServiceErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Kimlik doğrulanamadı"),
            ServiceErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Erişim engellendi"),
            _ => (StatusCodes.Status400BadRequest, "Geçersiz istek")
        };

        var result = Problem(detail: message, statusCode: status, title: title);
        if (code is not null && result is ObjectResult { Value: ProblemDetails problem })
        {
            problem.Extensions["code"] = code;
        }

        return result;
    }

    protected ActionResult ValidationFailure(IEnumerable<string> errors)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["errors"] = errors.ToArray()
        })
        {
            Title = "Doğrulama hatası",
            Status = StatusCodes.Status400BadRequest
        };
        return BadRequest(problem);
    }

    protected ActionResult<T> FromResult<T>(ServiceResult<T> result) =>
        result.IsSuccess ? Ok(result.Value) : Failure(result.ErrorType!.Value, result.Error!, result.Code);

    /// <summary>İzin yoksa 403 FORBIDDEN_SCOPE, yalnızca dönem engelliyorsa 409 TERM_LOCKED döner; izin varsa null.</summary>
    protected async Task<ActionResult?> EnsureAsync(
        IAccessScopeService access, Permission permission, AccessTarget target, CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        if (AccessRules.IsAllowed(profile, permission, target))
        {
            return null;
        }

        return AccessRules.IsBlockedOnlyByTerm(profile, permission, target)
            ? Failure(ServiceErrorType.Conflict, TermLockedMessage, ErrorCodes.TermLocked)
            : Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
    }
}
```

- [x] **Step 6: `PasswordRules.cs`** — `GenerateDefaultPassword` metodunu ve XML yorumunu **sil**. `Validate` metodu ve `MinLength` aynı kalır.

- [x] **Step 7: `PasswordChangeRequiredFilter.cs`** — `OnAuthorizationAsync` içindeki `state` sorgusundan sonuna kadar olan kısmı şununla değiştir. Sınıfın geri kalanı ve `Problem` yardımcısı aynı kalır; `ErrorCode` sabiti `ErrorCodes.PasswordChangeRequired` olarak kullanılır:

```csharp
        var state = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.MustChangePassword, u.SecurityStamp, u.IsActive })
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (state is null)
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Oturum geçersiz",
                "Kullanıcı bulunamadı. Lütfen tekrar giriş yapın.", "USER_NOT_FOUND");
            return;
        }

        if (!state.IsActive)
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Hesap pasif",
                "Hesabınız pasifleştirilmiş.", ErrorCodes.UserInactive);
            return;
        }

        if (!string.Equals(principal.FindFirstValue(AppClaimTypes.SecurityStamp), state.SecurityStamp, StringComparison.Ordinal))
        {
            context.Result = Problem(StatusCodes.Status401Unauthorized, "Oturum güncel değil",
                "Yetkileriniz veya şifreniz değişti. Lütfen tekrar giriş yapın.", ErrorCodes.SessionStale);
            return;
        }

        if (state.MustChangePassword && !metadata.OfType<AllowWhilePasswordChangeRequiredAttribute>().Any())
        {
            context.Result = Problem(StatusCodes.Status403Forbidden, "Şifre değişikliği gerekli",
                "Devam etmeden önce şifrenizi değiştirmelisiniz.", ErrorCodes.PasswordChangeRequired);
        }
```
Ayrıca `public const string ErrorCode = "PASSWORD_CHANGE_REQUIRED";` satırını sil ve sınıf özetindeki "Token'daki rol..." cümlesini "Token'daki güvenlik damgası veritabanındakiyle uyuşmuyorsa yeniden giriş istenir." olarak güncelle.

- [x] **Step 8: `AcademicYearFormat.cs`** (eski `CoursesController.ValidateAcademicYear` buraya taşınır):

```csharp
namespace SelcukSDS.Api.Common;

public static class AcademicYearFormat
{
    /// <summary>Geçerliyse null, değilse hata mesajı döner. Biçim: YYYY-YYYY, ardışık yıllar.</summary>
    public static string? Validate(string academicYear)
    {
        var parts = academicYear.Trim().Split('-');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var start) || !int.TryParse(parts[1], out var end))
        {
            return "Akademik yıl YYYY-YYYY biçiminde olmalıdır (örn. 2026-2027).";
        }

        if (end != start + 1)
        {
            return "Akademik yılın ikinci kısmı ilk kısmın bir fazlası olmalıdır (örn. 2026-2027).";
        }

        return start is < 2000 or > 2100 ? "Akademik yıl 2000-2100 aralığında olmalıdır." : null;
    }
}
```

- [x] **Step 9: `TermLabels.cs`**

```csharp
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Common;

public static class TermLabels
{
    public static string Season(TermSeason season) => season switch
    {
        TermSeason.Fall => "Güz",
        TermSeason.Spring => "Bahar",
        TermSeason.Summer => "Yaz",
        _ => season.ToString()
    };

    public static string Format(string academicYear, TermSeason season) => $"{academicYear} {Season(season)}";
}
```

---

### Task 6: Erişim servisi, kapsam filtresi ve denetim kaydı

**Files:**
- Create: `backend/Services/Access/AccessScopeService.cs`
- Create: `backend/Services/Access/ScopeAuthorizationFilter.cs`
- Create: `backend/Services/Audit/AuditActions.cs`, `backend/Services/Audit/AuditLogger.cs`

- [x] **Step 1: `AccessScopeService.cs`**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Department and term of an offering, needed to evaluate offering-level permissions.</summary>
public sealed record OfferingContext(int OfferingId, int DepartmentId, TermStatus TermStatus)
{
    public AccessTarget ToTarget() => new(DepartmentId, OfferingId, TermStatus);
}

public interface IAccessScopeService
{
    Task<AccessProfile> GetProfileAsync(CancellationToken ct = default);
    Task<bool> CanAsync(Permission permission, AccessTarget target, CancellationToken ct = default);
    Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default);
    Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default);

    /// <summary>Offerings the caller may view (faculty: all; head: own departments; staff: assigned).</summary>
    Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default);
}

public sealed class AccessScopeService(AppDbContext db, ICurrentUser currentUser) : IAccessScopeService
{
    private AccessProfile? _profile;

    public async Task<AccessProfile> GetProfileAsync(CancellationToken ct = default)
    {
        if (_profile is not null)
        {
            return _profile;
        }

        var userId = currentUser.RequireUserId();

        var roles = await db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.UserId == userId && a.RevokedAt == null)
            .Select(a => new { a.Role, a.DepartmentId })
            .ToListAsync(ct);

        var staff = await db.OfferingStaff.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .Select(s => new { s.OfferingId, s.Role })
            .ToListAsync(ct);

        _profile = new AccessProfile(
            userId,
            roles.Any(r => r.Role == OrgRole.FacultyManagement),
            roles.Where(r => r.Role == OrgRole.DepartmentHead && r.DepartmentId != null)
                .Select(r => r.DepartmentId!.Value)
                .ToHashSet(),
            staff.GroupBy(s => s.OfferingId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Any(x => x.Role == StaffRole.Responsible) ? StaffRole.Responsible : StaffRole.Assistant));

        return _profile;
    }

    public async Task<bool> CanAsync(Permission permission, AccessTarget target, CancellationToken ct = default) =>
        AccessRules.IsAllowed(await GetProfileAsync(ct), permission, target);

    public Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default) =>
        db.CourseOfferings.AsNoTracking()
            .Where(o => o.Id == offeringId)
            .Select(o => new OfferingContext(o.Id, o.Course.DepartmentId, o.Term.Status))
            .FirstOrDefaultAsync(ct);

    public Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default) =>
        db.Exams.AsNoTracking()
            .Where(e => e.Id == examId)
            .Select(e => new OfferingContext(e.OfferingId, e.Offering.Course.DepartmentId, e.Offering.Term.Status))
            .FirstOrDefaultAsync(ct);

    public async Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default)
    {
        var profile = await GetProfileAsync(ct);
        var query = db.CourseOfferings.AsNoTracking();
        if (profile.IsFacultyManagement)
        {
            return query;
        }

        var heads = profile.HeadOfDepartmentIds.ToList();
        var offerings = profile.OfferingRoles.Keys.ToList();
        return query.Where(o => heads.Contains(o.Course.DepartmentId) || offerings.Contains(o.Id));
    }
}
```

- [x] **Step 2: `ScopeAuthorizationFilter.cs`**

```csharp
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Overrides the default permission the scope filter demands for this action.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ScopePermissionAttribute(Permission permission) : Attribute
{
    public Permission Permission { get; } = permission;
}

/// <summary>In a Closed term the action is allowed for the responsible instructor (reason required by the action).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowClosedTermCorrectionAttribute : Attribute;

/// <summary>
/// Global, fail-closed guard for every action that has an <c>examId</c> or <c>offeringId</c> route value.
/// GET/HEAD → ViewOffering; other methods → EditExam unless [ScopePermission] says otherwise.
/// Not visible → 404; visible but not allowed → 403 FORBIDDEN_SCOPE; allowed in an Active term → 409 TERM_LOCKED.
/// </summary>
public sealed class ScopeAuthorizationFilter(IAccessScopeService access) : IAsyncAuthorizationFilter
{
    public const string ContextItemKey = "sds.offering-context";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.Result is not null || context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var ct = context.HttpContext.RequestAborted;
        OfferingContext? scope;
        if (TryGetInt(context.RouteData, "examId", out var examId))
        {
            scope = await access.GetExamContextAsync(examId, ct);
        }
        else if (TryGetInt(context.RouteData, "offeringId", out var offeringId))
        {
            scope = await access.GetOfferingContextAsync(offeringId, ct);
        }
        else
        {
            return;
        }

        var profile = scope is null ? null : await access.GetProfileAsync(ct);
        if (scope is null || !AccessRules.IsAllowed(profile!, Permission.ViewOffering, scope.ToTarget()))
        {
            context.Result = Problem(StatusCodes.Status404NotFound, "Kayıt bulunamadı", "İstenen kayıt bulunamadı.", null);
            return;
        }

        var metadata = context.ActionDescriptor.EndpointMetadata;
        var method = context.HttpContext.Request.Method;
        var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        var permission = metadata.OfType<ScopePermissionAttribute>().FirstOrDefault()?.Permission
            ?? (isRead ? Permission.ViewOffering : Permission.EditExam);

        if (scope.TermStatus == TermStatus.Closed && metadata.OfType<AllowClosedTermCorrectionAttribute>().Any())
        {
            permission = Permission.CorrectScoreInClosedTerm;
        }

        var target = scope.ToTarget();
        if (!AccessRules.IsAllowed(profile!, permission, target))
        {
            context.Result = AccessRules.IsBlockedOnlyByTerm(profile!, permission, target)
                ? Problem(StatusCodes.Status409Conflict, "Dönem kilitli", "Dönemin durumu bu işleme izin vermiyor.", Common.ErrorCodes.TermLocked)
                : Problem(StatusCodes.Status403Forbidden, "Erişim engellendi", "Bu işlem için yetkiniz yok.", Common.ErrorCodes.ForbiddenScope);
            return;
        }

        context.HttpContext.Items[ContextItemKey] = scope;
    }

    private static bool TryGetInt(RouteData routeData, string key, out int value)
    {
        value = 0;
        return routeData.Values.TryGetValue(key, out var raw) &&
               int.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static ObjectResult Problem(int status, string title, string detail, string? code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        return new ObjectResult(problem) { StatusCode = status };
    }
}
```

- [x] **Step 3: `AuditActions.cs`**

```csharp
namespace SelcukSDS.Api.Services.Audit;

public static class AuditActions
{
    public const string UserCreated = "UserCreated";
    public const string UserUpdated = "UserUpdated";
    public const string UserDeactivated = "UserDeactivated";
    public const string UserActivated = "UserActivated";
    public const string PasswordResetIssued = "PasswordResetIssued";
    public const string PasswordResetRejected = "PasswordResetRejected";
    public const string OrgRoleAssigned = "OrgRoleAssigned";
    public const string OrgRoleRevoked = "OrgRoleRevoked";
    public const string StaffAssigned = "StaffAssigned";
    public const string StaffRevoked = "StaffRevoked";
    public const string TermCreated = "TermCreated";
    public const string TermStatusChanged = "TermStatusChanged";
    public const string DepartmentCreated = "DepartmentCreated";
    public const string DepartmentUpdated = "DepartmentUpdated";
    public const string CatalogCourseCreated = "CatalogCourseCreated";
    public const string CatalogCourseUpdated = "CatalogCourseUpdated";
    public const string OfferingCreated = "OfferingCreated";
    public const string ScoreCorrectedInClosedTerm = "ScoreCorrectedInClosedTerm";
}
```

- [x] **Step 4: `AuditLogger.cs`**

```csharp
using System.Globalization;
using System.Text.Json;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Audit;

public interface IAuditLogger
{
    /// <summary>
    /// Adds an audit row to the current DbContext. It is persisted by the caller's next SaveChanges,
    /// so it commits or fails together with the business change.
    /// </summary>
    void Record(
        string action,
        string entityType,
        object entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? departmentId = null);
}

public sealed class AuditLogger(AppDbContext db, ICurrentUser currentUser) : IAuditLogger
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Record(
        string action,
        string entityType,
        object entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? departmentId = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = DateTime.UtcNow,
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = Convert.ToString(entityId, CultureInfo.InvariantCulture) ?? string.Empty,
            DepartmentId = departmentId,
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues, Json),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues, Json),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        });
    }
}
```

---

### Task 7: Sözleşmeler (DTO'lar)

**Files:**
- Create: `backend/Contracts/OrganizationContracts.cs`
- Modify: `backend/Contracts/AuthContracts.cs`, `AdminContracts.cs`, `CourseContracts.cs`, `ExamContracts.cs`

- [x] **Step 1: `OrganizationContracts.cs`**

```csharp
using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

// ---------- Bölümler ----------
public sealed record DepartmentDto(int Id, string Code, string Name, bool IsActive, int? HeadUserId, string? HeadFullName);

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
    int? Semester, int? Credit, decimal? Ects, int OfferingCount);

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
    IReadOnlyList<StaffMemberDto> Staff, int ExamCount);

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
    string EntityId, int? DepartmentId, string? OldValuesJson, string? NewValuesJson, string? Reason);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
```

- [x] **Step 2: `AuthContracts.cs`** — `UserInfoDto` ve `LoginResponse` tanımlarını değiştir:

```csharp
public sealed record UserInfoDto(
    int Id,
    string PersonnelId,
    string FullName,
    string Email,
    string? Title,
    int? HomeDepartmentId,
    string? HomeDepartmentName,
    bool MustChangePassword,
    bool IsFacultyManagement);

public sealed record LoginResponse(
    string Token,
    DateTime ExpiresAt,
    bool MustChangePassword,
    UserInfoDto User);
```
Dosyanın başındaki `using SelcukSDS.Api.Domain;` satırını sil; artık kullanılmıyor.

- [x] **Step 3: `AdminContracts.cs`** — "Şifre sıfırlama talepleri" ve "Kullanıcılar" bölümlerini (dosyanın başından `// ---------- Notlandırma yönetmeliği ----------` satırına kadar) şununla değiştir:

```csharp
// ---------- Şifre sıfırlama talepleri ----------

public sealed record PasswordResetRequestDto(
    int Id,
    int UserId,
    string UserFullName,
    string UserEmail,
    string PersonnelId,
    int? HomeDepartmentId,
    DateTime RequestDate,
    PasswordResetStatus Status,
    int? ProcessedByUserId,
    string? ProcessedByFullName,
    DateTime? ProcessedAt);

/// <summary>Onay sonucu: geçici şifre yalnızca bu yanıtta bir kez döner.</summary>
public sealed record PasswordResetApprovalResponse(PasswordResetRequestDto Request, string TemporaryPassword, DateTime ExpiresAt);

// ---------- Kullanıcılar ----------

public sealed record UserDto(
    int Id,
    string PersonnelId,
    string FullName,
    string? Title,
    string Email,
    int? HomeDepartmentId,
    string? HomeDepartmentName,
    bool IsActive,
    bool MustChangePassword,
    DateTime CreatedAt,
    bool IsFacultyManagement,
    IReadOnlyList<int> HeadOfDepartmentIds);

public sealed record UserDirectoryItemDto(int Id, string FullName, string? Title, string Email, int? HomeDepartmentId, string? HomeDepartmentName);

public sealed class SaveUserRequest
{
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

    [Range(1, int.MaxValue, ErrorMessage = "Kadro bölümü seçilmelidir.")]
    public int HomeDepartmentId { get; set; }
}

public sealed record CreateUserResponse(UserDto User, string TemporaryPassword, DateTime TemporaryPasswordExpiresAt);

public sealed record TemporaryPasswordResponse(int UserId, string TemporaryPassword, DateTime ExpiresAt);

```

- [x] **Step 4: `CourseContracts.cs`** — `CourseDto`, `CourseRequestBase`, `CreateCourseRequest`, `UpdateCourseRequest` tanımlarını **sil**. Yalnızca `BolognaCourseOutcomesResponse` kalır; `using System.ComponentModel.DataAnnotations;` satırı da silinir.

- [x] **Step 5: `ExamContracts.cs`**
  - `CreateExamRequest` içinden `[Required] public int CourseId { get; set; }` özelliğini sil. Sınav artık route'taki `offeringId` ile oluşturuluyor.
  - `ExamSummaryDto`, `ExamAnalysisResponse` ve `TermEvaluationResponse` kayıtlarında `int CourseId` parametresini `int OfferingId` olarak yeniden adlandır. Sıra ve diğer alanlar aynı kalır.
  - `UpdateStudentScoreRequest` ve `BatchUpdateStudentScoresRequest` sınıflarına şunu ekle:

```csharp
    /// <summary>Kapalı dönemde zorunlu düzeltme gerekçesi.</summary>
    [MaxLength(1000)]
    public string? Reason { get; set; }
```

---

### Task 8: Kimlik, şifre ve seed servisleri

**Files:**
- Modify: `backend/Services/JwtTokenService.cs`, `AuthService.cs`, `PasswordResetService.cs`
- Create: `backend/Data/SeedOptions.cs`
- Modify: `backend/Data/DbSeeder.cs`, `DatabaseInitializer.cs`

- [x] **Step 1: `JwtTokenService.cs`**
  - `IJwtTokenService.CreateToken(User user)` imzasını `CreateToken(User user, bool isFacultyManagement)` yap; uygulamayı da buna uydur.
  - `Claims` sözlüğünden `[AppClaimTypes.Role] = user.Role.ToString(),` satırını sil.
  - Yerine şunları ekle:

```csharp
                [AppClaimTypes.SecurityStamp] = user.SecurityStamp,
                [AppClaimTypes.FacultyManagement] = isFacultyManagement ? "true" : "false",
```

- [x] **Step 2: `AuthService.cs` dosyasını tümüyle değiştir.**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public interface IAuthService
{
    Task<ServiceResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default);

    Task<ServiceResult<LoginResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default);

    /// <summary>Kullanıcı varsa ve bekleyen talebi yoksa yeni bir <c>Pending</c> talep oluşturur. Hesap varlığını dışarı sızdırmaz.</summary>
    Task RequestPasswordResetAsync(string email, CancellationToken ct = default);

    Task<ServiceResult<UserInfoDto>> GetUserInfoAsync(int userId, CancellationToken ct = default);
}

public sealed class AuthService(
    AppDbContext db,
    IPasswordHasher hasher,
    IJwtTokenService tokenService,
    ILogger<AuthService> logger) : IAuthService
{
    // Var olmayan kullanıcılar için de BCrypt doğrulaması yaparak zamanlama farkını azaltır.
    private static readonly Lazy<string> DummyHash = new(() => BCrypt.Net.BCrypt.HashPassword("dummy-password-1", 11));

    private const string InvalidCredentials = "E-posta veya şifre hatalı.";

    public async Task<ServiceResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = EmailNormalizer.Normalize(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null || !user.IsActive)
        {
            hasher.Verify(request.Password, DummyHash.Value);
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, InvalidCredentials);
        }

        if (!hasher.Verify(request.Password, user.PasswordHash))
        {
            logger.LogWarning("Başarısız giriş denemesi: kullanıcı {UserId}", user.Id);
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, InvalidCredentials);
        }

        if (user.MustChangePassword && user.TempPasswordExpiresAt is { } expiresAt && expiresAt < DateTime.UtcNow)
        {
            return ServiceResult<LoginResponse>.Fail(
                ServiceErrorType.Unauthorized,
                "Geçici şifrenizin süresi doldu. Lütfen yeni bir şifre sıfırlama talebi oluşturun.",
                ErrorCodes.TempPasswordExpired);
        }

        return ServiceResult<LoginResponse>.Ok(await BuildLoginResponseAsync(user, ct));
    }

    public async Task<ServiceResult<LoginResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Unauthorized, "Kullanıcı bulunamadı.");
        }

        if (!hasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Mevcut şifre hatalı.");
        }

        if (request.NewPassword != request.ConfirmNewPassword)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Yeni şifreler eşleşmiyor.");
        }

        if (PasswordRules.Validate(request.NewPassword) is { } policyError)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, policyError);
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            return ServiceResult<LoginResponse>.Fail(ServiceErrorType.Validation, "Yeni şifre mevcut şifreyle aynı olamaz.");
        }

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.MustChangePassword = false;
        user.TempPasswordExpiresAt = null;
        user.SecurityStamp = SecurityStamps.New();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Kullanıcı {UserId} şifresini değiştirdi.", user.Id);
        return ServiceResult<LoginResponse>.Ok(await BuildLoginResponseAsync(user, ct));
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        var normalized = EmailNormalizer.Normalize(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized && u.IsActive, ct);
        if (user is null)
        {
            logger.LogInformation("Kayıtlı olmayan veya pasif hesap için şifre sıfırlama talebi yok sayıldı.");
            return;
        }

        var hasPending = await db.PasswordResetRequests
            .AnyAsync(r => r.UserId == user.Id && r.Status == PasswordResetStatus.Pending, ct);
        if (hasPending)
        {
            return;
        }

        db.PasswordResetRequests.Add(new PasswordResetRequest
        {
            UserId = user.Id,
            RequestDate = DateTime.UtcNow,
            Status = PasswordResetStatus.Pending
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Kullanıcı {UserId} için şifre sıfırlama talebi oluşturuldu.", user.Id);
    }

    public async Task<ServiceResult<UserInfoDto>> GetUserInfoAsync(int userId, CancellationToken ct = default)
    {
        var info = await ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == userId)).FirstOrDefaultAsync(ct);
        return info is null
            ? ServiceResult<UserInfoDto>.Fail(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.")
            : ServiceResult<UserInfoDto>.Ok(info);
    }

    public static IQueryable<UserInfoDto> ProjectUserInfo(IQueryable<User> query) =>
        query.Select(u => new UserInfoDto(
            u.Id,
            u.PersonnelId,
            u.FullName,
            u.Email,
            u.Title,
            u.HomeDepartmentId,
            u.HomeDepartment != null ? u.HomeDepartment.Name : null,
            u.MustChangePassword,
            u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement)));

    private async Task<LoginResponse> BuildLoginResponseAsync(User user, CancellationToken ct)
    {
        var info = await ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == user.Id)).FirstAsync(ct);
        var (token, expiresAt) = tokenService.CreateToken(user, info.IsFacultyManagement);
        return new LoginResponse(token, expiresAt, user.MustChangePassword, info);
    }
}
```

> Not: `BuildLoginResponseAsync` içindeki `AsNoTracking` sorgusu, `ChangePasswordAsync` kaydettikten sonra çalıştığı için güncel `MustChangePassword` değerini okur.

- [x] **Step 3: `PasswordResetService.cs` dosyasını tümüyle değiştir.**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services;

public interface IPasswordResetService
{
    /// <param name="departmentIds">null: tüm talepler (Dekanlık); aksi hâlde kadro bölümü bu listede olan kullanıcıların talepleri.</param>
    Task<IReadOnlyList<PasswordResetRequestDto>> ListAsync(
        PasswordResetStatus? status, IReadOnlyCollection<int>? departmentIds, CancellationToken ct = default);

    /// <summary>Talebi onaylar; rastgele geçici şifre üretir (yalnızca bu yanıtta bir kez döner).</summary>
    Task<ServiceResult<PasswordResetApprovalResponse>> ApproveAsync(int requestId, int processedByUserId, CancellationToken ct = default);

    Task<ServiceResult<PasswordResetRequestDto>> RejectAsync(int requestId, int processedByUserId, CancellationToken ct = default);
}

public sealed class PasswordResetService(
    AppDbContext db,
    ITemporaryPasswordService temporaryPasswords,
    IAuditLogger audit,
    ILogger<PasswordResetService> logger) : IPasswordResetService
{
    public async Task<IReadOnlyList<PasswordResetRequestDto>> ListAsync(
        PasswordResetStatus? status, IReadOnlyCollection<int>? departmentIds, CancellationToken ct = default)
    {
        var query = db.PasswordResetRequests.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(r => r.Status == status);
        }

        if (departmentIds is not null)
        {
            var ids = departmentIds.ToList();
            query = query.Where(r => r.User.HomeDepartmentId != null && ids.Contains(r.User.HomeDepartmentId.Value));
        }

        return await Project(query.OrderByDescending(r => r.RequestDate)).ToListAsync(ct);
    }

    public async Task<ServiceResult<PasswordResetApprovalResponse>> ApproveAsync(int requestId, int processedByUserId, CancellationToken ct = default)
    {
        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
        {
            return ServiceResult<PasswordResetApprovalResponse>.Fail(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        if (request.Status != PasswordResetStatus.Pending)
        {
            return ServiceResult<PasswordResetApprovalResponse>.Fail(ServiceErrorType.Conflict,
                $"Bu talep zaten işlenmiş (durum: {request.Status}).");
        }

        var temporaryPassword = temporaryPasswords.IssueTo(request.User, DateTime.UtcNow);
        MarkProcessed(request, PasswordResetStatus.Approved, processedByUserId);
        audit.Record(AuditActions.PasswordResetIssued, nameof(User), request.UserId,
            newValues: new { RequestId = request.Id }, departmentId: request.User.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Şifre sıfırlama talebi {RequestId} kullanıcı {AdminId} tarafından onaylandı.", requestId, processedByUserId);

        var dto = await Project(db.PasswordResetRequests.AsNoTracking().Where(r => r.Id == requestId)).FirstAsync(ct);
        return ServiceResult<PasswordResetApprovalResponse>.Ok(
            new PasswordResetApprovalResponse(dto, temporaryPassword, request.User.TempPasswordExpiresAt!.Value));
    }

    public async Task<ServiceResult<PasswordResetRequestDto>> RejectAsync(int requestId, int processedByUserId, CancellationToken ct = default)
    {
        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
        {
            return ServiceResult<PasswordResetRequestDto>.Fail(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        if (request.Status != PasswordResetStatus.Pending)
        {
            return ServiceResult<PasswordResetRequestDto>.Fail(ServiceErrorType.Conflict,
                $"Bu talep zaten işlenmiş (durum: {request.Status}).");
        }

        MarkProcessed(request, PasswordResetStatus.Rejected, processedByUserId);
        audit.Record(AuditActions.PasswordResetRejected, nameof(User), request.UserId,
            newValues: new { RequestId = request.Id }, departmentId: request.User.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        var dto = await Project(db.PasswordResetRequests.AsNoTracking().Where(r => r.Id == requestId)).FirstAsync(ct);
        return ServiceResult<PasswordResetRequestDto>.Ok(dto);
    }

    private static void MarkProcessed(PasswordResetRequest request, PasswordResetStatus status, int processedByUserId)
    {
        request.Status = status;
        request.ProcessedByUserId = processedByUserId;
        request.ProcessedAt = DateTime.UtcNow;
    }

    private static IQueryable<PasswordResetRequestDto> Project(IQueryable<PasswordResetRequest> query) =>
        query.Select(r => new PasswordResetRequestDto(
            r.Id,
            r.UserId,
            r.User.FullName,
            r.User.Email,
            r.User.PersonnelId,
            r.User.HomeDepartmentId,
            r.RequestDate,
            r.Status,
            r.ProcessedByUserId,
            r.ProcessedByUser != null ? r.ProcessedByUser.FullName : null,
            r.ProcessedAt));
}
```

- [x] **Step 4: `SeedOptions.cs`**

```csharp
namespace SelcukSDS.Api.Data;

public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>true: demo dönem, bölüm başkanı, öğretim elemanları ve dersler de oluşturulur (yalnızca geliştirme).</summary>
    public bool Demo { get; set; }

    /// <summary>Demo hesaplarının ortak şifresi. Demo=true iken zorunludur; koda yazılmaz.</summary>
    public string? DemoPassword { get; set; }
}
```

- [x] **Step 5: `DbSeeder.cs` dosyasını tümüyle değiştir.**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Api.Data;

/// <summary>Idempotent başlangıç verisi. Her açılışta güvenle çalıştırılabilir.</summary>
public static class DbSeeder
{
    public const string FacultyCode = "TEKNOLOJI";
    public const string DeanEmail = "dekanlik@selcuk.edu.tr";
    public const string DepartmentHeadEmail = "ogretim@selcuk.edu.tr";
    public const string InstructorEmail = "ahmet@selcuk.edu.tr";
    public const string SecondInstructorEmail = "zeynep@selcuk.edu.tr";
    public const string DemoAcademicYear = "2026-2027";

    public static async Task SeedAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, CancellationToken ct = default)
    {
        if (options.Demo && string.IsNullOrWhiteSpace(options.DemoPassword))
        {
            throw new InvalidOperationException("Seed:Demo etkinken Seed:DemoPassword yapılandırılmalıdır.");
        }

        var faculty = await db.Faculties.FirstOrDefaultAsync(f => f.Code == FacultyCode, ct);
        if (faculty is null)
        {
            faculty = new Faculty { Code = FacultyCode, Name = "Teknoloji Fakültesi" };
            db.Faculties.Add(faculty);
            await db.SaveChangesAsync(ct);
        }

        var bm = await EnsureDepartmentAsync(db, faculty.Id, "BM", "Bilgisayar Mühendisliği", ct);
        await EnsureDepartmentAsync(db, faculty.Id, "EEM", "Elektrik-Elektronik Mühendisliği", ct);
        await EnsureDepartmentAsync(db, faculty.Id, "MM", "Makine Mühendisliği", ct);

        var dean = await db.Users.FirstOrDefaultAsync(u => u.Email == DeanEmail, ct);
        if (dean is null)
        {
            dean = new User { Email = DeanEmail, PersonnelId = "10001", FullName = "Dekanlık Yöneticisi" };
            if (options.Demo)
            {
                dean.PasswordHash = hasher.Hash(options.DemoPassword!);
            }
            else
            {
                var temporary = new TemporaryPasswordService(hasher).IssueTo(dean, DateTime.UtcNow);
                logger.LogWarning(
                    "İlk Dekanlık hesabı oluşturuldu: {Email}. Geçici şifre (yalnızca bu kez gösterilir): {TemporaryPassword}",
                    DeanEmail, temporary);
            }

            db.Users.Add(dean);
            await db.SaveChangesAsync(ct);
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = dean.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty.Id, AssignedById = dean.Id
            });
        }

        if (!await db.OpticalFormSettings.AnyAsync(ct))
        {
            db.OpticalFormSettings.Add(new OpticalFormSetting
            {
                Name = "Selçuk Standart Optik Form",
                IsActive = true,
                StudentNoStart = 1,
                StudentNoEnd = 9,
                ExamTypeCol = 10,
                FullNameStart = 11,
                FullNameEnd = 40,
                BookletCol = 41,
                AnswersStart = 42,
                QuestionCount = 25
            });
        }

        if (!await db.GradingRules.AnyAsync(ct))
        {
            db.GradingRules.Add(new GradingRule
            {
                SchemeName = GradingDefaults.SchemeName,
                MidtermWeight = GradingDefaults.MidtermWeight,
                FinalWeight = GradingDefaults.FinalWeight,
                MakeupWeight = GradingDefaults.FinalWeight,
                LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges)
            });
        }

        await db.SaveChangesAsync(ct);

        if (options.Demo)
        {
            await SeedDemoAsync(db, hasher, logger, options.DemoPassword!, faculty, bm, dean, ct);
        }
    }

    private static async Task SeedDemoAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, string password,
        Faculty faculty, Department bm, User dean, CancellationToken ct)
    {
        var term = await db.AcademicTerms.FirstOrDefaultAsync(
            t => t.FacultyId == faculty.Id && t.AcademicYear == DemoAcademicYear && t.Season == TermSeason.Fall, ct);
        if (term is null)
        {
            term = new AcademicTerm
            {
                FacultyId = faculty.Id,
                AcademicYear = DemoAcademicYear,
                Season = TermSeason.Fall,
                Status = TermStatus.Active,
                StartDate = new DateOnly(2026, 9, 21),
                EndDate = new DateOnly(2027, 1, 29)
            };
            db.AcademicTerms.Add(term);
            await db.SaveChangesAsync(ct);
        }

        var head = await EnsureDemoUserAsync(db, hasher, password, DepartmentHeadEmail, "12345", "Sunum Demo Öğretim Üyesi", "Doç. Dr.", bm.Id, ct);
        var ahmet = await EnsureDemoUserAsync(db, hasher, password, InstructorEmail, "20002", "Ahmet Yılmaz", "Dr. Öğr. Üyesi", bm.Id, ct);
        var zeynep = await EnsureDemoUserAsync(db, hasher, password, SecondInstructorEmail, "20003", "Zeynep Kaya", "Arş. Gör.", bm.Id, ct);

        if (!await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == bm.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
        {
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = head.Id, Role = OrgRole.DepartmentHead, DepartmentId = bm.Id, AssignedById = dean.Id
            });
        }

        var bil301 = await EnsureCourseAsync(db, bm.Id, "BIL301", "Veri Yapıları ve Algoritmalar", 5, ct);
        var bil202 = await EnsureCourseAsync(db, bm.Id, "BIL202", "Nesne Yönelimli Programlama", 3, ct);

        var off301 = await EnsureOfferingAsync(db, bil301.Id, term.Id, ct);
        var off202 = await EnsureOfferingAsync(db, bil202.Id, term.Id, ct);

        await EnsureStaffAsync(db, off301.Id, head.Id, StaffRole.Responsible, dean.Id, ct);
        await EnsureStaffAsync(db, off301.Id, ahmet.Id, StaffRole.Assistant, head.Id, ct);
        await EnsureStaffAsync(db, off202.Id, ahmet.Id, StaffRole.Responsible, head.Id, ct);
        await EnsureStaffAsync(db, off202.Id, zeynep.Id, StaffRole.Assistant, ahmet.Id, ct);

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed: demo dönem, bölüm başkanı, öğretim elemanları ve ders açılışları hazır.");
    }

    private static async Task<Department> EnsureDepartmentAsync(AppDbContext db, int facultyId, string code, string name, CancellationToken ct)
    {
        var dept = await db.Departments.FirstOrDefaultAsync(d => d.FacultyId == facultyId && d.Code == code, ct);
        if (dept is not null)
        {
            return dept;
        }

        dept = new Department { FacultyId = facultyId, Code = code, Name = name };
        db.Departments.Add(dept);
        await db.SaveChangesAsync(ct);
        return dept;
    }

    private static async Task<User> EnsureDemoUserAsync(
        AppDbContext db, IPasswordHasher hasher, string password, string email, string personnelId,
        string fullName, string title, int departmentId, CancellationToken ct)
    {
        var normalized = EmailNormalizer.Normalize(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized, ct);
        if (user is not null)
        {
            return user;
        }

        user = new User
        {
            Email = normalized,
            PersonnelId = personnelId,
            FullName = fullName,
            Title = title,
            HomeDepartmentId = departmentId,
            PasswordHash = hasher.Hash(password)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user;
    }

    private static async Task<Course> EnsureCourseAsync(AppDbContext db, int departmentId, string code, string name, int semester, CancellationToken ct)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.DepartmentId == departmentId && c.CourseCode == code, ct);
        if (course is not null)
        {
            return course;
        }

        course = new Course { DepartmentId = departmentId, CourseCode = code, CourseName = name, Semester = semester, Credit = 3, Ects = 5 };
        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        return course;
    }

    private static async Task<CourseOffering> EnsureOfferingAsync(AppDbContext db, int courseId, int termId, CancellationToken ct)
    {
        var offering = await db.CourseOfferings.FirstOrDefaultAsync(o => o.CourseId == courseId && o.TermId == termId, ct);
        if (offering is not null)
        {
            return offering;
        }

        offering = new CourseOffering { CourseId = courseId, TermId = termId };
        db.CourseOfferings.Add(offering);
        await db.SaveChangesAsync(ct);
        return offering;
    }

    private static async Task EnsureStaffAsync(AppDbContext db, int offeringId, int userId, StaffRole role, int assignedById, CancellationToken ct)
    {
        if (!await db.OfferingStaff.AnyAsync(s => s.OfferingId == offeringId && s.UserId == userId && s.RevokedAt == null, ct))
        {
            db.OfferingStaff.Add(new OfferingStaff { OfferingId = offeringId, UserId = userId, Role = role, AssignedById = assignedById });
        }
    }
}
```

- [x] **Step 6: `DatabaseInitializer.InitializeAsync`**
  - İmzayı `InitializeAsync(IServiceProvider services, bool seed, SeedOptions seedOptions, CancellationToken ct = default)` yap.
  - Gövdedeki seed çağrısını `await DbSeeder.SeedAsync(db, hasher, logger, seedOptions, ct);` olarak değiştir.

---

### Task 9: Controller'lar

**Files:**
- Create: `backend/Services/ExamProjections.cs`
- Create: `backend/Controllers/DepartmentsController.cs`, `TermsController.cs`, `RoleAssignmentsController.cs`, `CatalogCoursesController.cs`, `OfferingsController.cs`, `AuditLogsController.cs`, `MeController.cs`
- Modify (tümüyle değiştir): `backend/Controllers/UsersController.cs`, `PasswordResetsController.cs`
- Modify: `backend/Controllers/ExamController.cs`, `AuthController.cs`, `GradingRulesController.cs`, `OpticalSettingsController.cs`
- Delete: `backend/Controllers/CoursesController.cs`

- [x] **Step 1: `ExamProjections.cs`**

```csharp
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public static class ExamProjections
{
    public static IQueryable<ExamSummaryDto> Summary(IQueryable<Exam> query) =>
        query.Select(e => new ExamSummaryDto(
            e.Id,
            e.OfferingId,
            e.Offering.Course.CourseCode,
            e.Offering.Course.CourseName,
            e.Offering.Term.AcademicYear,
            e.ExamType,
            e.EvaluationType,
            e.MaxScore,
            e.QuestionCount,
            e.BookletCount,
            e.DistributePointsDynamically,
            e.AllowMultipleCorrectOptions,
            e.CurrentStep,
            e.IsCompleted,
            e.Students.Count,
            e.OpticalRecords.Count,
            e.OpticalRecords.Count(r => r.MatchedExamStudentId != null && r.MatchType != MatchType.Unmatched),
            e.OpticalRecords.Count(r => r.MatchedExamStudentId == null || r.MatchType == MatchType.Unmatched),
            e.Questions.Count));
}
```

- [x] **Step 2: `DepartmentsController.cs`**

```csharp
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

[Route("api/departments")]
public sealed class DepartmentsController(AppDbContext db, IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> List(CancellationToken ct) =>
        Ok(await Project(db.Departments.AsNoTracking().OrderBy(d => d.Name)).ToListAsync(ct));

    [HttpPost]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<DepartmentDto>> Create([FromBody] SaveDepartmentRequest request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Departments.AnyAsync(d => d.Code == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} kodlu bölüm zaten tanımlı.");
        }

        var facultyId = await db.Faculties.Select(f => f.Id).FirstAsync(ct);
        var department = new Department { FacultyId = facultyId, Code = code, Name = request.Name.Trim(), IsActive = request.IsActive };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Departments.Add(department);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.DepartmentCreated, nameof(Department), department.Id,
            newValues: new { department.Code, department.Name, department.IsActive }, departmentId: department.Id);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.Departments.AsNoTracking().Where(d => d.Id == department.Id)).FirstAsync(ct));
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<DepartmentDto>> Update(int id, [FromBody] SaveDepartmentRequest request, CancellationToken ct)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (department is null)
        {
            return Failure(ServiceErrorType.NotFound, "Bölüm bulunamadı.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Departments.AnyAsync(d => d.Id != id && d.Code == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} kodlu bölüm zaten tanımlı.");
        }

        var old = new { department.Code, department.Name, department.IsActive };
        department.Code = code;
        department.Name = request.Name.Trim();
        department.IsActive = request.IsActive;
        audit.Record(AuditActions.DepartmentUpdated, nameof(Department), department.Id,
            oldValues: old, newValues: new { department.Code, department.Name, department.IsActive }, departmentId: department.Id);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.Departments.AsNoTracking().Where(d => d.Id == id)).FirstAsync(ct));
    }

    private IQueryable<DepartmentDto> Project(IQueryable<Department> query) =>
        query.Select(d => new DepartmentDto(
            d.Id,
            d.Code,
            d.Name,
            d.IsActive,
            db.UserRoleAssignments
                .Where(a => a.DepartmentId == d.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                .Select(a => (int?)a.UserId)
                .FirstOrDefault(),
            db.UserRoleAssignments
                .Where(a => a.DepartmentId == d.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                .Select(a => a.User.FullName)
                .FirstOrDefault()));
}
```

- [x] **Step 3: `TermsController.cs`**

```csharp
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

[Route("api/terms")]
public sealed class TermsController(AppDbContext db, IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TermDto>>> List(CancellationToken ct)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .OrderByDescending(t => t.AcademicYear).ThenByDescending(t => t.Season)
            .ToListAsync(ct);
        return Ok(terms.Select(ToDto).ToList());
    }

    [HttpPost]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<TermDto>> Create([FromBody] CreateTermRequest request, CancellationToken ct)
    {
        if (AcademicYearFormat.Validate(request.AcademicYear) is { } yearError)
        {
            return Failure(ServiceErrorType.Validation, yearError);
        }

        if (request.EndDate <= request.StartDate)
        {
            return Failure(ServiceErrorType.Validation, "Dönem bitiş tarihi başlangıç tarihinden sonra olmalıdır.");
        }

        var year = request.AcademicYear.Trim();
        var facultyId = await db.Faculties.Select(f => f.Id).FirstAsync(ct);
        if (await db.AcademicTerms.AnyAsync(t => t.FacultyId == facultyId && t.AcademicYear == year && t.Season == request.Season, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{TermLabels.Format(year, request.Season)} dönemi zaten tanımlı.");
        }

        var term = new AcademicTerm
        {
            FacultyId = facultyId,
            AcademicYear = year,
            Season = request.Season,
            Status = TermStatus.Draft,
            StartDate = request.StartDate,
            EndDate = request.EndDate
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.AcademicTerms.Add(term);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.TermCreated, nameof(AcademicTerm), term.Id,
            newValues: new { term.AcademicYear, term.Season, term.StartDate, term.EndDate });
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(ToDto(term));
    }

    /// <summary>Dönemi bir sonraki duruma taşır: Taslak → Aktif → Kapalı → Arşiv. Geri dönüş yoktur.</summary>
    [HttpPost("{id:int}/advance")]
    [Authorize(Policy = Policies.FacultyManagement)]
    public async Task<ActionResult<TermDto>> Advance(int id, CancellationToken ct)
    {
        var term = await db.AcademicTerms.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (term is null)
        {
            return Failure(ServiceErrorType.NotFound, "Dönem bulunamadı.");
        }

        TermStatus? next = term.Status switch
        {
            TermStatus.Draft => TermStatus.Active,
            TermStatus.Active => TermStatus.Closed,
            TermStatus.Closed => TermStatus.Archived,
            _ => null
        };

        if (next is null)
        {
            return Failure(ServiceErrorType.Conflict, "Arşivlenmiş dönem değiştirilemez.", ErrorCodes.TermLocked);
        }

        var old = term.Status;
        term.Status = next.Value;
        audit.Record(AuditActions.TermStatusChanged, nameof(AcademicTerm), term.Id,
            oldValues: new { Status = old }, newValues: new { term.Status });
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(term));
    }

    private static TermDto ToDto(AcademicTerm t) =>
        new(t.Id, t.AcademicYear, t.Season, t.Status, t.StartDate, t.EndDate, TermLabels.Format(t.AcademicYear, t.Season));
}
```

- [x] **Step 4: `RoleAssignmentsController.cs`**

```csharp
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
```

- [x] **Step 5: `UsersController.cs` dosyasını tümüyle değiştir.**

```csharp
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

/// <summary>Hesap yönetimi. Dekanlık tüm fakülteyi, bölüm başkanı kadro bölümü kendi bölümü olan kullanıcıları yönetir.</summary>
[Route("api/users")]
public sealed class UsersController(
    AppDbContext db,
    IAccessScopeService access,
    ITemporaryPasswordService temporaryPasswords,
    IAuditLogger audit,
    ICurrentUser currentUser) : ApiControllerBase
{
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

        if (await EnsureAsync(access, Permission.ManageUsers, new AccessTarget(DepartmentId: request.HomeDepartmentId), ct) is { } deniedNew)
        {
            return deniedNew;
        }

        if (await ValidateAsync(request, existingUserId: id, ct) is { } invalid)
        {
            return invalid;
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

        return Ok(await Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstAsync(ct));
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<ActionResult<UserDto>> Deactivate(int id, CancellationToken ct) => await SetActiveAsync(id, false, ct);

    [HttpPost("{id:int}/activate")]
    public async Task<ActionResult<UserDto>> Activate(int id, CancellationToken ct) => await SetActiveAsync(id, true, ct);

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

    private async Task<ActionResult?> ValidateAsync(SaveUserRequest request, int? existingUserId, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == request.HomeDepartmentId && d.IsActive, ct))
        {
            return Failure(ServiceErrorType.Validation, "Kadro bölümü bulunamadı veya pasif.");
        }

        var email = EmailNormalizer.Normalize(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email && u.Id != existingUserId, ct))
        {
            return Failure(ServiceErrorType.Conflict, "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten var.");
        }

        var personnelId = request.PersonnelId.Trim();
        if (await db.Users.AnyAsync(u => u.PersonnelId == personnelId && u.Id != existingUserId, ct))
        {
            return Failure(ServiceErrorType.Conflict, "Bu personel ID ile kayıtlı bir kullanıcı zaten var.");
        }

        return null;
    }

    /// <summary>null: kullanıcının hesap yönetme yetkisi yok.</summary>
    private async Task<IQueryable<User>?> ManageableUsersAsync(CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        if (profile.IsFacultyManagement)
        {
            return db.Users.AsNoTracking();
        }

        if (profile.HeadOfDepartmentIds.Count == 0)
        {
            return null;
        }

        var heads = profile.HeadOfDepartmentIds.ToList();
        return db.Users.AsNoTracking().Where(u => u.HomeDepartmentId != null && heads.Contains(u.HomeDepartmentId.Value));
    }

    private static IQueryable<UserDto> Project(IQueryable<User> query) =>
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
```

- [x] **Step 6: `PasswordResetsController.cs` dosyasını tümüyle değiştir.**

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

/// <summary>Talep, kullanıcının kadro bölümünün başkanına düşer; Dekanlık tüm talepleri işleyebilir.</summary>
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
        IReadOnlyCollection<int>? departments = profile.IsFacultyManagement ? null : profile.HeadOfDepartmentIds.ToList();
        if (departments is { Count: 0 })
        {
            return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
        }

        return Ok(await service.ListAsync(status, departments, ct));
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
            .Select(r => new { r.User.HomeDepartmentId })
            .FirstOrDefaultAsync(ct);

        if (request is null)
        {
            return Failure(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        return await EnsureAsync(access, Permission.ProcessPasswordResets, new AccessTarget(DepartmentId: request.HomeDepartmentId), ct);
    }
}
```

- [x] **Step 7: `CatalogCoursesController.cs`**

Bologna'dan öğrenme çıktısı getirme mantığı, eski `CoursesController.Create` içindeki bloğun aynısıdır.

```csharp
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

/// <summary>Bölüm ders kataloğu. Görüntüleme tüm personele açık; ekleme/düzenleme Dekanlık ve ilgili bölüm başkanı.</summary>
[Route("api/catalog-courses")]
public sealed class CatalogCoursesController(
    AppDbContext db,
    IAccessScopeService access,
    IBolognaService bologna,
    IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CatalogCourseDto>>> List(
        [FromQuery] int? departmentId, [FromQuery] string? search, CancellationToken ct)
    {
        var query = db.Courses.AsNoTracking();
        if (departmentId is not null)
        {
            query = query.Where(c => c.DepartmentId == departmentId);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = db.Database.IsNpgsql()
                ? query.Where(c => EF.Functions.ILike(c.CourseCode, $"%{term}%") || EF.Functions.ILike(c.CourseName, $"%{term}%"))
                : query.Where(c => c.CourseCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                   c.CourseName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return Ok(await Project(query.OrderBy(c => c.CourseCode)).ToListAsync(ct));
    }

    [HttpGet("bologna-outcomes")]
    public async Task<ActionResult<BolognaCourseOutcomesResponse>> LookupBolognaOutcomes(
        [FromQuery] string courseCode, [FromQuery] string? courseName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
        {
            return Failure(ServiceErrorType.Validation, "Sorgulanacak ders kodu belirtilmelidir.");
        }

        return Ok(await bologna.FetchCourseOutcomesAsync(courseCode, courseName, ct));
    }

    [HttpPost]
    public async Task<ActionResult<CatalogCourseDto>> Create([FromBody] SaveCatalogCourseRequest request, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: request.DepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (!await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct))
        {
            return Failure(ServiceErrorType.Validation, "Bölüm bulunamadı.");
        }

        var code = NormalizeCode(request.CourseCode);
        if (await db.Courses.AnyAsync(c => c.DepartmentId == request.DepartmentId && c.CourseCode == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} dersi bu bölümün kataloğunda zaten var.");
        }

        var course = new Course
        {
            DepartmentId = request.DepartmentId,
            CourseCode = code,
            CourseName = request.CourseName.Trim(),
            Semester = request.Semester,
            Credit = request.Credit,
            Ects = request.Ects
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        await AddInitialOutcomesAsync(course, ct);
        audit.Record(AuditActions.CatalogCourseCreated, nameof(Course), course.Id,
            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects },
            departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.Courses.AsNoTracking().Where(c => c.Id == course.Id)).FirstAsync(ct));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CatalogCourseDto>> Update(int id, [FromBody] SaveCatalogCourseRequest request, CancellationToken ct)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (course is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: course.DepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (request.DepartmentId != course.DepartmentId)
        {
            return Failure(ServiceErrorType.Validation, "Dersin bölümü değiştirilemez.");
        }

        var code = NormalizeCode(request.CourseCode);
        if (await db.Courses.AnyAsync(c => c.Id != id && c.DepartmentId == course.DepartmentId && c.CourseCode == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} dersi bu bölümün kataloğunda zaten var.");
        }

        var old = new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects };
        course.CourseCode = code;
        course.CourseName = request.CourseName.Trim();
        course.Semester = request.Semester;
        course.Credit = request.Credit;
        course.Ects = request.Ects;
        audit.Record(AuditActions.CatalogCourseUpdated, nameof(Course), course.Id, oldValues: old,
            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects },
            departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.Courses.AsNoTracking().Where(c => c.Id == id)).FirstAsync(ct));
    }

    /// <summary>Yeni ders için Bologna öğrenme çıktılarını getirir ve soruları eşit parçalara böler (eski davranış).</summary>
    private async Task AddInitialOutcomesAsync(Course course, CancellationToken ct)
    {
        var result = await bologna.FetchCourseOutcomesAsync(course.CourseCode, course.CourseName, ct);
        if (result.Outcomes.Count == 0)
        {
            return;
        }

        const int defaultQuestionCount = 25;
        var outcomeCount = result.Outcomes.Count;
        var chunkSize = Math.Max(1, defaultQuestionCount / outcomeCount);

        db.LearningOutcomes.AddRange(result.Outcomes.Select((description, index) =>
        {
            var start = index * chunkSize + 1;
            var end = index == outcomeCount - 1 ? defaultQuestionCount : Math.Min(defaultQuestionCount, (index + 1) * chunkSize);
            var mapped = start <= end ? Enumerable.Range(start, end - start + 1).ToList() : [1];
            return new LearningOutcome
            {
                CourseId = course.Id,
                Description = description,
                MappedQuestionNumbersJson = JsonSerializer.Serialize(mapped)
            };
        }));
    }

    private static string NormalizeCode(string code) =>
        new string(code.Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant();

    private static IQueryable<CatalogCourseDto> Project(IQueryable<Course> query) =>
        query.Select(c => new CatalogCourseDto(
            c.Id, c.DepartmentId, c.Department.Name, c.CourseCode, c.CourseName,
            c.Semester, c.Credit, c.Ects, c.Offerings.Count));
}
```

- [x] **Step 8: `OfferingsController.cs`**

```csharp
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
/// Ders açılışları, ders ekibi, sınav oluşturma ve dönem değerlendirmesi.
/// {offeringId} içeren tüm uçlar ScopeAuthorizationFilter ile korunur.
/// </summary>
[Route("api/offerings")]
public sealed class OfferingsController(
    AppDbContext db,
    IAccessScopeService access,
    ICurrentUser currentUser,
    IAuditLogger audit,
    IScoringService scoringService,
    ILogger<OfferingsController> logger) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OfferingDto>>> List([FromQuery] int? termId, [FromQuery] bool mine, CancellationToken ct)
    {
        var query = await access.VisibleOfferingsAsync(ct);
        if (mine)
        {
            var own = (await access.GetProfileAsync(ct)).OfferingRoles.Keys.ToList();
            query = query.Where(o => own.Contains(o.Id));
        }

        if (termId is not null)
        {
            query = query.Where(o => o.TermId == termId);
        }

        return Ok(await Project(query.OrderByDescending(o => o.Term.AcademicYear).ThenBy(o => o.Course.CourseCode)).ToListAsync(ct));
    }

    [HttpGet("{offeringId:int}")]
    public async Task<ActionResult<OfferingDto>> Get(int offeringId, CancellationToken ct) =>
        Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));

    [HttpPost]
    public async Task<ActionResult<OfferingDto>> Create([FromBody] CreateOfferingRequest request, CancellationToken ct)
    {
        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CourseId, ct);
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TermId, ct);
        if (course is null || term is null)
        {
            return Failure(ServiceErrorType.Validation, "Ders veya dönem bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.CreateOffering, new AccessTarget(course.DepartmentId, null, term.Status), ct) is { } denied)
        {
            return denied;
        }

        if (await db.CourseOfferings.AnyAsync(o => o.CourseId == course.Id && o.TermId == term.Id, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{course.CourseCode} bu dönem için zaten açılmış.");
        }

        var offering = new CourseOffering { CourseId = course.Id, TermId = term.Id };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.CourseOfferings.Add(offering);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.OfferingCreated, nameof(CourseOffering), offering.Id,
            newValues: new { offering.CourseId, offering.TermId }, departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offering.Id)).FirstAsync(ct));
    }

    [HttpPost("{offeringId:int}/responsibles")]
    [ScopePermission(Permission.AssignResponsible)]
    public Task<ActionResult<OfferingDto>> AddResponsible(int offeringId, [FromBody] AssignStaffRequest request, CancellationToken ct) =>
        AddStaffAsync(offeringId, request.UserId, StaffRole.Responsible, ct);

    [HttpPost("{offeringId:int}/assistants")]
    [ScopePermission(Permission.AssignAssistant)]
    public Task<ActionResult<OfferingDto>> AddAssistant(int offeringId, [FromBody] AssignStaffRequest request, CancellationToken ct) =>
        AddStaffAsync(offeringId, request.UserId, StaffRole.Assistant, ct);

    [HttpDelete("{offeringId:int}/responsibles/{staffId:int}")]
    [ScopePermission(Permission.AssignResponsible)]
    public Task<ActionResult<OfferingDto>> RemoveResponsible(int offeringId, int staffId, CancellationToken ct) =>
        RemoveStaffAsync(offeringId, staffId, StaffRole.Responsible, ct);

    [HttpDelete("{offeringId:int}/assistants/{staffId:int}")]
    [ScopePermission(Permission.AssignAssistant)]
    public Task<ActionResult<OfferingDto>> RemoveAssistant(int offeringId, int staffId, CancellationToken ct) =>
        RemoveStaffAsync(offeringId, staffId, StaffRole.Assistant, ct);

    [HttpGet("{offeringId:int}/exams")]
    public async Task<ActionResult<IReadOnlyList<ExamSummaryDto>>> ListExams(int offeringId, CancellationToken ct) =>
        Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.OfferingId == offeringId).OrderBy(e => e.ExamType)).ToListAsync(ct));

    /// <summary>Ders açılışı için sınav (Vize / Final / Bütünleme) başlatır veya mevcut sınavı döner.</summary>
    [HttpPost("{offeringId:int}/exams")]
    public async Task<ActionResult<ExamSummaryDto>> CreateOrGetExam(int offeringId, [FromBody] CreateExamRequest request, CancellationToken ct)
    {
        var existing = await db.Exams.FirstOrDefaultAsync(e => e.OfferingId == offeringId && e.ExamType == request.ExamType, ct);
        if (existing is not null)
        {
            if (existing.EvaluationType != request.EvaluationType)
            {
                existing.EvaluationType = request.EvaluationType;
                if (request.QuestionCount > 0 && !existing.IsCompleted)
                {
                    existing.QuestionCount = request.QuestionCount;
                }

                await db.SaveChangesAsync(ct);
            }

            return Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == existing.Id)).FirstAsync(ct));
        }

        var exam = new Exam
        {
            OfferingId = offeringId,
            ExamType = request.ExamType,
            EvaluationType = request.EvaluationType,
            MaxScore = request.MaxScore > 0 ? request.MaxScore : 100m,
            QuestionCount = request.QuestionCount > 0 ? request.QuestionCount : 25,
            BookletCount = request.BookletCount is >= 1 and <= 26 ? request.BookletCount : 1,
            DistributePointsDynamically = request.DistributePointsDynamically,
            AllowMultipleCorrectOptions = request.AllowMultipleCorrectOptions,
            CurrentStep = 1,
            IsCompleted = false
        };

        db.Exams.Add(exam);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Ders açılışı {OfferingId} için {ExamType} sınavı ({ExamId}) oluşturuldu.", offeringId, request.ExamType, exam.Id);

        return Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == exam.Id)).FirstAsync(ct));
    }

    [HttpGet("{offeringId:int}/term-evaluation")]
    public async Task<ActionResult<TermEvaluationResponse>> GetTermEvaluation(int offeringId, CancellationToken ct) =>
        FromResult(await scoringService.GetTermEvaluationAsync(offeringId, ct));

    [HttpGet("{offeringId:int}/term-evaluation/export-excel")]
    public async Task<IActionResult> ExportTermEvaluationExcel(int offeringId, CancellationToken ct)
    {
        var result = await scoringService.ExportTermEvaluationExcelAsync(offeringId, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var (content, fileName) = result.Value;
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private async Task<ActionResult<OfferingDto>> AddStaffAsync(int offeringId, int userId, StaffRole role, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct))
        {
            return Failure(ServiceErrorType.Validation, "Kullanıcı bulunamadı veya pasif.");
        }

        if (await db.OfferingStaff.AnyAsync(s => s.OfferingId == offeringId && s.UserId == userId && s.RevokedAt == null, ct))
        {
            return Failure(ServiceErrorType.Conflict, "Kullanıcı bu derste zaten görevli.");
        }

        var departmentId = await db.CourseOfferings.Where(o => o.Id == offeringId).Select(o => o.Course.DepartmentId).FirstAsync(ct);
        var staff = new OfferingStaff
        {
            OfferingId = offeringId,
            UserId = userId,
            Role = role,
            AssignedById = currentUser.RequireUserId(),
            AssignedAt = DateTime.UtcNow
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.OfferingStaff.Add(staff);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.StaffAssigned, nameof(OfferingStaff), staff.Id,
            newValues: new { staff.OfferingId, staff.UserId, staff.Role }, departmentId: departmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));
    }

    private async Task<ActionResult<OfferingDto>> RemoveStaffAsync(int offeringId, int staffId, StaffRole role, CancellationToken ct)
    {
        var staff = await db.OfferingStaff.Include(s => s.Offering).ThenInclude(o => o.Course)
            .FirstOrDefaultAsync(s => s.Id == staffId && s.OfferingId == offeringId && s.Role == role && s.RevokedAt == null, ct);
        if (staff is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders ekibi kaydı bulunamadı.");
        }

        if (role == StaffRole.Responsible &&
            await db.OfferingStaff.CountAsync(s => s.OfferingId == offeringId && s.Role == StaffRole.Responsible && s.RevokedAt == null, ct) <= 1)
        {
            return Failure(ServiceErrorType.Conflict, "Dersin en az bir sorumlu öğretim elemanı kalmalıdır.");
        }

        staff.RevokedAt = DateTime.UtcNow;
        staff.RevokedById = currentUser.RequireUserId();
        audit.Record(AuditActions.StaffRevoked, nameof(OfferingStaff), staff.Id,
            oldValues: new { staff.OfferingId, staff.UserId, staff.Role }, departmentId: staff.Offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));
    }

    private static IQueryable<OfferingDto> Project(IQueryable<CourseOffering> query) =>
        query.Select(o => new OfferingDto(
            o.Id,
            o.CourseId,
            o.Course.CourseCode,
            o.Course.CourseName,
            o.Course.DepartmentId,
            o.Course.Department.Name,
            o.TermId,
            o.Term.AcademicYear,
            o.Term.Season,
            o.Term.Status,
            o.Staff.Where(s => s.RevokedAt == null)
                .OrderBy(s => s.Role).ThenBy(s => s.User.FullName)
                .Select(s => new StaffMemberDto(s.Id, s.UserId, s.User.FullName, s.User.Title, s.User.Email, s.Role, s.AssignedAt))
                .ToList(),
            o.Exams.Count));
}
```

- [x] **Step 9: `AuditLogsController.cs`**

```csharp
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
```

- [x] **Step 10: `MeController.cs`**

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

[Route("api/me")]
public sealed class MeController(AppDbContext db, IAccessScopeService access, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Menü ve ekran yetkileri için kullanıcının rolleri ve atandığı ders açılışları.</summary>
    [HttpGet("profile")]
    public async Task<ActionResult<MeProfileDto>> Profile(CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await AuthService.ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == userId)).FirstOrDefaultAsync(ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        var profile = await access.GetProfileAsync(ct);
        var headIds = profile.HeadOfDepartmentIds.ToList();
        var heads = await db.Departments.AsNoTracking()
            .Where(d => headIds.Contains(d.Id))
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentRefDto(d.Id, d.Code, d.Name))
            .ToListAsync(ct);

        var offerings = await db.OfferingStaff.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .OrderByDescending(s => s.Offering.Term.AcademicYear).ThenBy(s => s.Offering.Course.CourseCode)
            .Select(s => new MyOfferingDto(
                s.OfferingId, s.Offering.Course.CourseCode, s.Offering.Course.CourseName, s.Offering.TermId,
                s.Offering.Term.AcademicYear, s.Offering.Term.Season, s.Offering.Term.Status, s.Role))
            .ToListAsync(ct);

        return Ok(new MeProfileDto(user, profile.IsFacultyManagement, heads, offerings));
    }
}
```

- [x] **Step 11: `ExamController.cs` değişiklikleri**
  1. Kurucuyu `ExamController(AppDbContext db, IScoringService scoringService, IMatchingService matchingService, IAuditLogger audit, ILogger<ExamController> logger, IBolognaService? bolognaService = null)` yap. `ICurrentUser` kaldırılır; `using SelcukSDS.Api.Services.Access;` ve `using SelcukSDS.Api.Services.Audit;` eklenir.
  2. `AccessDeniedMessage` sabitini, `List` ve `CreateOrGet` action'larını (`[HttpGet]` / `[HttpPost]` kökleri), `CheckAccessAsync` ve `ProjectSummary` metotlarını **sil**.
  3. Dosyadaki şu bloğun **tüm** tekrarlarını sil (Edit `replace_all`). Erişim artık `ScopeAuthorizationFilter` ile sağlanıyor:
```csharp
        if (await CheckAccessAsync(examId, ct) is { } denied)
        {
            return denied;
        }

```
  4. `ProjectSummary(` çağrılarını `ExamProjections.Summary(` ile değiştir (`replace_all`).
  5. `GetExamBolognaOutcomes` içinde `.Include(e => e.Course)` ifadesini `.Include(e => e.Offering).ThenInclude(o => o.Course)` ile değiştir. `exam.Course.CourseCode, exam.Course.CourseName` ifadesini `exam.Offering.Course.CourseCode, exam.Offering.Course.CourseName` ile değiştir.
  6. `UpdateStudentScore` ve `BatchUpdateScores` action'larını şununla değiştir:

```csharp
    /// <summary>Adım 4: Tek bir öğrencinin düzeltilmiş sınav puanını günceller. Kapalı dönemde yalnızca sorumlu, gerekçeyle.</summary>
    [HttpPut("{examId:int}/students/{studentId:int}/score")]
    [AllowClosedTermCorrection]
    public async Task<ActionResult<ExamStudentDto>> UpdateStudentScore(
        int examId, int studentId, [FromBody] UpdateStudentScoreRequest request, CancellationToken ct)
    {
        if (ClosedTermReasonError(request.Reason) is { } reasonError)
        {
            return reasonError;
        }

        RecordClosedTermCorrection(examId, new
        {
            studentId, request.RawScore, request.ProjectScore, request.BonusScore, request.ManualAdjustment, request.FinalExamScore
        }, request.Reason);
        return FromResult(await scoringService.UpdateStudentScoreAsync(examId, studentId, request, ct));
    }

    /// <summary>Adım 4: Birden fazla öğrencinin puanlarını topluca günceller. Kapalı dönemde yalnızca sorumlu, gerekçeyle.</summary>
    [HttpPut("{examId:int}/scores")]
    [AllowClosedTermCorrection]
    public async Task<ActionResult<ScoresOverviewResponse>> BatchUpdateScores(
        int examId, [FromBody] BatchUpdateStudentScoresRequest request, CancellationToken ct)
    {
        if (ClosedTermReasonError(request.Reason) is { } reasonError)
        {
            return reasonError;
        }

        RecordClosedTermCorrection(examId, new { request.Items }, request.Reason);
        return FromResult(await scoringService.BatchUpdateStudentScoresAsync(examId, request, ct));
    }

    private OfferingContext? ScopeContext =>
        HttpContext?.Items[ScopeAuthorizationFilter.ContextItemKey] as OfferingContext;

    private ActionResult? ClosedTermReasonError(string? reason) =>
        ScopeContext is { TermStatus: TermStatus.Closed } && string.IsNullOrWhiteSpace(reason)
            ? Failure(ServiceErrorType.Validation, "Kapalı dönemde not düzeltmesi için gerekçe zorunludur.", ErrorCodes.ReasonRequired)
            : null;

    /// <summary>Audit row is added before the service call so the service's SaveChanges persists both together.</summary>
    private void RecordClosedTermCorrection(int examId, object payload, string? reason)
    {
        if (ScopeContext is { TermStatus: TermStatus.Closed } scope)
        {
            audit.Record(AuditActions.ScoreCorrectedInClosedTerm, nameof(Exam), examId,
                newValues: payload, reason: reason, departmentId: scope.DepartmentId);
        }
    }
```

- [x] **Step 12: `AuthController.cs`**
  - `Me` action'ı `authService.GetUserInfoAsync(currentUser.RequireUserId(), ct)` çağrısıyla aynı kalır.
  - `FromResult` artık `Code` ilettiği için `TEMP_PASSWORD_EXPIRED` kodu istemciye otomatik ulaşır.
  - Dosyada `UserRole` kullanımı varsa kaldır.

- [x] **Step 13: `GradingRulesController.cs` ve `OpticalSettingsController.cs`**
  - `Policies.SystemSettingsAccess` ifadesini `Policies.FacultyManagement` ile değiştir (`replace_all`, iki dosyada).
  - Başka değişiklik yok.

- [x] **Step 14: `CoursesController.cs` dosyasını sil.**

---

### Task 10: `ScoringService`, `Program.cs`, ayarlar ve migration (build yeşile döner)

**Files:**
- Modify: `backend/Services/ScoringService.cs`, `backend/Program.cs`, `backend/appsettings.json`, `backend/appsettings.Development.json`, `docker-compose.yml`
- Create: `backend/Data/Migrations/*_InitialCreate.cs` (üretilir)

- [x] **Step 1: `ScoringService.cs` — eşleme tablosuna göre değiştir.**

| Satır (yaklaşık) | Eski | Yeni |
|---|---|---|
| 700 (`GetLearningOutcomesAsync`) | `db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct)` | `db.Exams.AsNoTracking().Include(e => e.Offering).FirstOrDefaultAsync(e => e.Id == examId, ct)` |
| 708, 764, 855 | `lo.CourseId == exam.CourseId` | `lo.CourseId == exam.Offering.CourseId` |
| 727 (`CompleteExamAsync`) | `.Include(e => e.Course)` | `.Include(e => e.Offering).ThenInclude(o => o.Course).Include(e => e.Offering).ThenInclude(o => o.Term)` |
| 770 | `CourseId = exam.CourseId,` | `CourseId = exam.Offering.CourseId,` |
| 800–803 | `exam.CourseId, exam.Course.CourseCode, exam.Course.CourseName, exam.Course.AcademicYear,` | `exam.OfferingId, exam.Offering.Course.CourseCode, exam.Offering.Course.CourseName, exam.Offering.Term.AcademicYear,` |
| 827 (`GetExamAnalysisAsync` / export) | `.Include(e => e.Course)` | `.Include(e => e.Offering).ThenInclude(o => o.Course).Include(e => e.Offering).ThenInclude(o => o.Term)` |
| 1748–1751 (`BuildExamAnalysis`) | `exam.CourseId, exam.Course?.CourseCode ?? ..., exam.Course?.CourseName ?? ..., exam.Course?.AcademicYear ?? ...` | `exam.OfferingId, exam.Offering?.Course?.CourseCode ?? string.Empty, exam.Offering?.Course?.CourseName ?? string.Empty, exam.Offering?.Term?.AcademicYear ?? string.Empty` |

Ardından `GetTermEvaluationAsync` metodunu (yaklaşık 1240–1288) şununla değiştir:

```csharp
    public async Task<ServiceResult<TermEvaluationResponse>> GetTermEvaluationAsync(
        int offeringId, CancellationToken ct = default)
    {
        var offering = await db.CourseOfferings
            .AsNoTracking()
            .Include(o => o.Course)
            .Include(o => o.Term)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);

        if (offering is null)
        {
            return ServiceResult<TermEvaluationResponse>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var completedExams = await db.Exams
            .AsNoTracking()
            .Include(e => e.Students)
            .Where(e => e.OfferingId == offeringId)
            .ToListAsync(ct);

        var midtermExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Midterm);
        var finalExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Final);
        var makeupExam = completedExams.FirstOrDefault(e => e.ExamType == ExamType.Makeup);

        if (completedExams.Count < 2)
        {
            return ServiceResult<TermEvaluationResponse>.Fail(
                ServiceErrorType.Validation,
                "Dönem Değerlendirme için derste en az 2 sınavın (Vize + Final veya Vize + Bütünleme) tamamlanmış olması gerekir.");
        }

        var gradingRule = await db.GradingRules.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct)
            ?? new GradingRule
            {
                SchemeName = GradingDefaults.SchemeName,
                MidtermWeight = GradingDefaults.MidtermWeight,
                FinalWeight = GradingDefaults.FinalWeight,
                MakeupWeight = GradingDefaults.FinalWeight,
                LetterGradeRangesJson = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges)
            };

        var ranges = GradingDefaults.Deserialize(gradingRule.LetterGradeRangesJson);
        if (ranges.Count == 0)
        {
            ranges = GradingDefaults.LetterGradeRanges;
        }

        var evaluation = BuildTermEvaluation(offering, midtermExam, finalExam, makeupExam, gradingRule.MidtermWeight, gradingRule.FinalWeight, ranges);
        return ServiceResult<TermEvaluationResponse>.Ok(evaluation);
    }
```

Ek değişiklikler:
- `ExportTermEvaluationExcelAsync(int courseId, ...)` parametresini `offeringId` olarak yeniden adlandır; içerdeki çağrıyı `GetTermEvaluationAsync(offeringId, ct)` yap.
- `IScoringService` arayüzündeki iki imzayı da aynı şekilde `offeringId` olarak güncelle.
- `BuildTermEvaluation(Course course, ...)` imzasını `BuildTermEvaluation(CourseOffering offering, ...)` olarak değiştir.
- Dönüşteki `course.Id, course.CourseCode, course.CourseName, course.AcademicYear,` ifadesini `offering.Id, offering.Course.CourseCode, offering.Course.CourseName, offering.Term.AcademicYear,` ile değiştir.

- [x] **Step 2: `Program.cs`**
  - Servis kayıtlarına ekle (mevcut `AddScoped<IScoringService...>` satırının altına):

```csharp
builder.Services.AddSingleton<ITemporaryPasswordService, TemporaryPasswordService>();
builder.Services.AddScoped<IAccessScopeService, AccessScopeService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
```

  - Controller filtrelerini şu hale getir:

```csharp
builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add<PasswordChangeRequiredFilter>();
        options.Filters.Add<ScopeAuthorizationFilter>();
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
```

  - `AddAuthorization` içindeki iki eski politikayı şununla değiştir:

```csharp
    options.AddPolicy(Policies.FacultyManagement, policy => policy.RequireClaim(AppClaimTypes.FacultyManagement, "true"));
```

  - Seed çağrısını şununla değiştir:

```csharp
if (configuration.GetValue("Database:AutoMigrate", true))
{
    var seedOptions = configuration.GetSection(SeedOptions.SectionName).Get<SeedOptions>() ?? new SeedOptions();
    await DatabaseInitializer.InitializeAsync(app.Services, seed: configuration.GetValue("Database:Seed", true), seedOptions);
}
```

  - `using SelcukSDS.Api.Services.Access;` ve `using SelcukSDS.Api.Services.Audit;` ekle.
  - Swagger açıklamasını "Sınav Değerlendirme Sistemi — Teknoloji Fakültesi" olarak güncelle.

- [x] **Step 3: `appsettings.Development.json`** — kök nesneye ekle:

```json
  "Seed": {
    "Demo": true,
    "DemoPassword": "<Seed__DemoPassword>"
  },
```

  > Bu yalnızca yerel geliştirme içindir. Production'da `Seed:Demo` false kalır ve Dekanlık geçici şifresi bir kez loga yazılır. `appsettings.json`'a `"Seed": { "Demo": false }` eklenir.

- [x] **Step 4: `docker-compose.yml`** — backend `environment` listesine ekle (yerel demo için):

```yaml
      Seed__Demo: "${SEED_DEMO:-false}"
      Seed__DemoPassword: "${SEED_DEMO_PASSWORD:-}"
```

- [x] **Step 5: Build.**

Run: `dotnet build backend/SelcukSDS.Api.csproj`
Expected: `0 Hata`.

Hata çıkarsa: kalan `UserRole`, `Course.AcademicYear`, `InstructorId` ve `exam.Course` kullanımlarını `grep -rn "UserRole\|InstructorId\|\.AcademicYear\|e\.Course\b\|exam\.Course\b" backend --include=*.cs` ile bul ve yukarıdaki eşlemeye göre düzelt.

- [x] **Step 6: Migration üret.**

Run:
```
dotnet tool restore
dotnet ef migrations add InitialCreate --project backend/SelcukSDS.Api.csproj --output-dir Data/Migrations
```
Expected: `Done.`. `backend/Data/Migrations/` altında üç dosya oluşur.

Migration dosyasında şunların bulunduğunu doğrula:
- `UX_UserRoleAssignments_ActiveDepartmentHead` filtresi,
- `UX_OfferingStaff_ActiveMember` filtresi,
- `CK_UserRoleAssignments_Scope` ve `CK_AcademicTerms_Dates` kısıtları.

Kontrol: `grep -n "ActiveDepartmentHead\|ActiveMember\|CK_UserRoleAssignments_Scope\|CK_AcademicTerms_Dates" backend/Data/Migrations/*_InitialCreate.cs`

- [x] **Step 7: Build tekrar.** Run: `dotnet build backend/SelcukSDS.Api.csproj`. Expected: `0 Hata`. Test projesi henüz derlenmez; bu Görev 11'de düzelir.

---

### Task 11: Test altyapısı ve eski testlerin yeni modele uyarlanması

**Files:**
- Create: `backend.tests/TestSupport/TestDb.cs`, `FakeCurrentUser.cs`, `OrgFixture.cs`, `FilterHarness.cs`
- Modify: `backend.tests/AuthFlowTests.cs`, `AdminAndCoursesControllerTests.cs`, `ComprehensiveSdsTests.cs`, `ExamScoringAndMatchingTests.cs`, `PasswordRulesTests.cs`

- [x] **Step 1: `TestSupport/TestDb.cs`**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Data;

namespace SelcukSDS.Tests.TestSupport;

internal static class TestDb
{
    public static AppDbContext Create() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"sds-{Guid.NewGuid()}").Options);
}
```

- [x] **Step 2: `TestSupport/FakeCurrentUser.cs`**

```csharp
using SelcukSDS.Api.Common;

namespace SelcukSDS.Tests.TestSupport;

internal sealed class FakeCurrentUser(int? userId) : ICurrentUser
{
    public bool IsAuthenticated => userId is not null;
    public int? UserId => userId;
    public int RequireUserId() => userId ?? throw new InvalidOperationException("No user.");
}
```

- [x] **Step 3: `TestSupport/OrgFixture.cs`**

Sentetik veriyle tüm rol ve dönem kombinasyonlarını kurar:

```csharp
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Tests.TestSupport;

/// <summary>
/// BM ve EEM bölümleri; Active/Closed/Archived dönemler;
/// Dean (FM), HeadBm, HeadEem, Responsible, Assistant, Outsider kullanıcıları;
/// BIL301 (BM) üç dönemde açık, EEM201 (EEM) Active dönemde açık; her açılışta bir Vize sınavı.
/// </summary>
internal sealed class OrgFixture
{
    public AppDbContext Db { get; } = TestDb.Create();
    public int FacultyId { get; private set; }
    public int BmId { get; private set; }
    public int EemId { get; private set; }
    public int DeanId { get; private set; }
    public int HeadBmId { get; private set; }
    public int HeadEemId { get; private set; }
    public int ResponsibleId { get; private set; }
    public int AssistantId { get; private set; }
    public int OutsiderId { get; private set; }
    public int ActiveOfferingId { get; private set; }
    public int ClosedOfferingId { get; private set; }
    public int ArchivedOfferingId { get; private set; }
    public int EemOfferingId { get; private set; }
    public int ActiveExamId { get; private set; }
    public int ClosedExamId { get; private set; }
    public int ArchivedExamId { get; private set; }
    public int EemExamId { get; private set; }
    public int ActiveTermId { get; private set; }

    public static async Task<OrgFixture> CreateAsync()
    {
        var f = new OrgFixture();
        var db = f.Db;

        var faculty = new Faculty { Code = "TEKNOLOJI", Name = "Teknoloji Fakültesi" };
        db.Faculties.Add(faculty);
        await db.SaveChangesAsync();
        f.FacultyId = faculty.Id;

        var bm = new Department { FacultyId = faculty.Id, Code = "BM", Name = "Bilgisayar Mühendisliği" };
        var eem = new Department { FacultyId = faculty.Id, Code = "EEM", Name = "Elektrik-Elektronik Mühendisliği" };
        db.Departments.AddRange(bm, eem);
        await db.SaveChangesAsync();
        (f.BmId, f.EemId) = (bm.Id, eem.Id);

        var dean = NewUser("dean", null);
        var headBm = NewUser("headbm", bm.Id);
        var headEem = NewUser("headeem", eem.Id);
        var responsible = NewUser("resp", bm.Id);
        var assistant = NewUser("asst", bm.Id);
        var outsider = NewUser("outsider", bm.Id);
        db.Users.AddRange(dean, headBm, headEem, responsible, assistant, outsider);
        await db.SaveChangesAsync();
        (f.DeanId, f.HeadBmId, f.HeadEemId, f.ResponsibleId, f.AssistantId, f.OutsiderId) =
            (dean.Id, headBm.Id, headEem.Id, responsible.Id, assistant.Id, outsider.Id);

        db.UserRoleAssignments.AddRange(
            new UserRoleAssignment { UserId = dean.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty.Id, AssignedById = dean.Id },
            new UserRoleAssignment { UserId = headBm.Id, Role = OrgRole.DepartmentHead, DepartmentId = bm.Id, AssignedById = dean.Id },
            new UserRoleAssignment { UserId = headEem.Id, Role = OrgRole.DepartmentHead, DepartmentId = eem.Id, AssignedById = dean.Id });

        var active = NewTerm(faculty.Id, TermSeason.Fall, TermStatus.Active);
        var closed = NewTerm(faculty.Id, TermSeason.Spring, TermStatus.Closed);
        var archived = NewTerm(faculty.Id, TermSeason.Summer, TermStatus.Archived);
        db.AcademicTerms.AddRange(active, closed, archived);

        var bil301 = new Course { DepartmentId = bm.Id, CourseCode = "BIL301", CourseName = "Veri Yapıları" };
        var eem201 = new Course { DepartmentId = eem.Id, CourseCode = "EEM201", CourseName = "Devre Teorisi" };
        db.Courses.AddRange(bil301, eem201);
        await db.SaveChangesAsync();
        f.ActiveTermId = active.Id;

        var offActive = new CourseOffering { CourseId = bil301.Id, TermId = active.Id };
        var offClosed = new CourseOffering { CourseId = bil301.Id, TermId = closed.Id };
        var offArchived = new CourseOffering { CourseId = bil301.Id, TermId = archived.Id };
        var offEem = new CourseOffering { CourseId = eem201.Id, TermId = active.Id };
        db.CourseOfferings.AddRange(offActive, offClosed, offArchived, offEem);
        await db.SaveChangesAsync();
        (f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId, f.EemOfferingId) =
            (offActive.Id, offClosed.Id, offArchived.Id, offEem.Id);

        foreach (var off in new[] { offActive, offClosed, offArchived })
        {
            db.OfferingStaff.Add(new OfferingStaff { OfferingId = off.Id, UserId = responsible.Id, Role = StaffRole.Responsible, AssignedById = headBm.Id });
            db.OfferingStaff.Add(new OfferingStaff { OfferingId = off.Id, UserId = assistant.Id, Role = StaffRole.Assistant, AssignedById = responsible.Id });
        }

        db.OfferingStaff.Add(new OfferingStaff { OfferingId = offEem.Id, UserId = headEem.Id, Role = StaffRole.Responsible, AssignedById = dean.Id });

        var exams = new[] { offActive, offClosed, offArchived, offEem }
            .Select(o => new Exam { OfferingId = o.Id, ExamType = ExamType.Midterm, QuestionCount = 5 })
            .ToArray();
        db.Exams.AddRange(exams);
        await db.SaveChangesAsync();
        (f.ActiveExamId, f.ClosedExamId, f.ArchivedExamId, f.EemExamId) = (exams[0].Id, exams[1].Id, exams[2].Id, exams[3].Id);

        return f;
    }

    private static User NewUser(string key, int? departmentId) => new()
    {
        Email = $"{key}@selcuk.edu.tr",
        PersonnelId = key.ToUpperInvariant(),
        FullName = key,
        PasswordHash = "x",
        HomeDepartmentId = departmentId
    };

    private static AcademicTerm NewTerm(int facultyId, TermSeason season, TermStatus status) => new()
    {
        FacultyId = facultyId,
        AcademicYear = "2026-2027",
        Season = season,
        Status = status,
        StartDate = new DateOnly(2026, 9, 1),
        EndDate = new DateOnly(2027, 6, 30)
    };
}
```

- [x] **Step 4: `TestSupport/FilterHarness.cs`**

```csharp
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Tests.TestSupport;

internal static class FilterHarness
{
    /// <summary>Public controller actions that take an examId or offeringId route value.</summary>
    public static IEnumerable<MethodInfo> ScopedActions() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Where(m => m.GetParameters().Any(p => p.Name is "examId" or "offeringId"));

    public static string HttpMethodOf(MethodInfo action) =>
        action.GetCustomAttributes<HttpMethodAttribute>().First().HttpMethods.First();

    public static async Task<IActionResult?> RunAsync(IAccessScopeService access, MethodInfo action, int routeId, string? httpMethod = null)
    {
        var routeKey = action.GetParameters().Any(p => p.Name == "examId") ? "examId" : "offeringId";
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "test"))
        };
        http.Request.Method = httpMethod ?? HttpMethodOf(action);

        var routeData = new RouteData();
        routeData.Values[routeKey] = routeId.ToString();

        var descriptor = new ControllerActionDescriptor
        {
            MethodInfo = action,
            ControllerTypeInfo = action.DeclaringType!.GetTypeInfo(),
            EndpointMetadata = action.GetCustomAttributes(true).Concat(action.DeclaringType!.GetCustomAttributes(true)).ToList()
        };

        var context = new AuthorizationFilterContext(new ActionContext(http, routeData, descriptor), new List<IFilterMetadata>());
        await new ScopeAuthorizationFilter(access).OnAuthorizationAsync(context);
        return context.Result;
    }

    public static int? StatusOf(IActionResult? result) => (result as ObjectResult)?.StatusCode;

    public static string? CodeOf(IActionResult? result) =>
        (result as ObjectResult)?.Value is ProblemDetails p && p.Extensions.TryGetValue("code", out var code) ? code?.ToString() : null;
}
```

- [x] **Step 5: `PasswordRulesTests.cs`** — `GenerateDefaultPassword` kullanan testleri **sil**. Kalan `Validate` testleri aynı kalır.

- [x] **Step 6: `AuthFlowTests.cs` uyarlaması**
  - `AddUser(string email, string personnelId, UserRole role, string password)` imzasını `AddUser(string email, string personnelId, string password)` yap; `Role = role` satırını kaldır.
  - Kurucu: `_resets = new PasswordResetService(_db, new TemporaryPasswordService(_hasher), new AuditLogger(_db, new FakeCurrentUser(null)), NullLogger<PasswordResetService>.Instance);`
  - `Login_WithValidCredentials_ReturnsTokenRoleAndFlag`: `Assert.Equal(UserRole.Admin, result.Value.Role);` satırını sil; testi `Login_WithValidCredentials_ReturnsTokenAndFlag` olarak yeniden adlandır.
  - `_resets.ListAsync(PasswordResetStatus.Pending)` çağrılarını `_resets.ListAsync(PasswordResetStatus.Pending, null)` yap.
  - `ApproveReset_SetsFormulaPassword_AndForcesPasswordChange` testini şununla değiştir:

```csharp
    [Fact]
    public async Task ApproveReset_IssuesRandomTemporaryPassword_AndForcesPasswordChange()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        var requestId = (await _resets.ListAsync(PasswordResetStatus.Pending, null)).Single().Id;

        var result = await _resets.ApproveAsync(requestId, _admin.Id);

        Assert.True(result.IsSuccess);
        var temporary = result.Value!.TemporaryPassword;
        Assert.NotEqual("ali12345*", temporary);
        Assert.Null(PasswordRules.Validate(temporary));

        var user = await _db.Users.SingleAsync(u => u.Id == _instructor.Id);
        Assert.True(user.MustChangePassword);
        Assert.DoesNotContain(temporary, user.PasswordHash);
        Assert.Single(await _db.AuditLogs.Where(a => a.Action == "PasswordResetIssued").ToListAsync());

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = temporary });
        Assert.True(login.IsSuccess);
        Assert.True(login.Value!.MustChangePassword);
    }

    [Fact]
    public async Task Login_WithExpiredTemporaryPassword_FailsWithCode()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        var requestId = (await _resets.ListAsync(PasswordResetStatus.Pending, null)).Single().Id;
        var temporary = (await _resets.ApproveAsync(requestId, _admin.Id)).Value!.TemporaryPassword;

        var user = await _db.Users.SingleAsync(u => u.Id == _instructor.Id);
        user.TempPasswordExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = temporary });
        Assert.False(login.IsSuccess);
        Assert.Equal(ErrorCodes.TempPasswordExpired, login.Code);
    }

    [Fact]
    public async Task Login_WithInactiveUser_FailsWithGenericMessage()
    {
        _instructor.IsActive = false;
        await _db.SaveChangesAsync();

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = "EskiSifre2026" });
        Assert.False(login.IsSuccess);
        Assert.Equal("E-posta veya şifre hatalı.", login.Error);
    }
```

  - Dosyadaki diğer testlerde `"ali12345*"` formül şifresine dayanan iddiaları, `ApproveAsync` sonucundaki `TemporaryPassword` ile değiştir.
  - "varsayılan şifreyle aynı olamaz" kontrolünü test eden bir test varsa sil; bu kural kaldırıldı.
  - `using SelcukSDS.Api.Common; using SelcukSDS.Api.Services.Audit; using SelcukSDS.Tests.TestSupport;` ekle.

- [x] **Step 7: `AdminAndCoursesControllerTests.cs`**
  - Dosyayı `SeedAndSettingsTests.cs` olarak yeniden adlandır (sınıf adı `SeedAndSettingsTests`).
  - Grading rules ve optical settings testleri aynen kalır.
  - `CoursesController` ve `UsersController` testleri **silinir**; yeni sürümleri Görev 14–15'te yazılır.
  - `FakeCurrentUser` iç sınıfı silinir.
  - Seed testi şununla değiştirilir:

```csharp
    [Fact]
    public async Task DbSeeder_Demo_IsIdempotent_AndCreatesOrganisation()
    {
        var options = new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" };
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, options);
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, options);

        Assert.Single(await _db.Faculties.ToListAsync());
        Assert.Equal(3, await _db.Departments.CountAsync());
        Assert.Equal(4, await _db.Users.CountAsync());
        Assert.Single(await _db.AcademicTerms.Where(t => t.Status == TermStatus.Active).ToListAsync());

        var dean = await _db.Users.SingleAsync(u => u.Email == DbSeeder.DeanEmail);
        Assert.True(_hasher.Verify("DemoPass2026!", dean.PasswordHash));
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == dean.Id && a.Role == OrgRole.FacultyManagement));

        var head = await _db.Users.SingleAsync(u => u.Email == DbSeeder.DepartmentHeadEmail);
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == head.Id && a.Role == OrgRole.DepartmentHead));

        Assert.Equal(2, await _db.CourseOfferings.CountAsync());
        Assert.Equal(4, await _db.OfferingStaff.CountAsync());
        Assert.Single(await _db.OpticalFormSettings.ToListAsync());
        Assert.Single(await _db.GradingRules.ToListAsync());
    }

    [Fact]
    public async Task DbSeeder_Production_CreatesOnlyDean_WithTemporaryPassword()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = false });

        var dean = Assert.Single(await _db.Users.ToListAsync());
        Assert.Equal(DbSeeder.DeanEmail, dean.Email);
        Assert.True(dean.MustChangePassword);
        Assert.NotNull(dean.TempPasswordExpiresAt);
        Assert.Empty(await _db.AcademicTerms.ToListAsync());
    }

    [Fact]
    public async Task DbSeeder_DemoWithoutPassword_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = true }));
```

- [x] **Step 8: `ComprehensiveSdsTests.cs`**
  - `SaveAnswerKey_WithDynamicPointDistribution...` testinde `CourseId = 1,` ifadesini `OfferingId = 1,` yap.
  - `BuildExamAnalysis_PresentationDataset...` testinde:
    - `CourseId = 1,` ifadesini `OfferingId = 1,` yap.
    - `Course = new Course { ... AcademicYear = "2026-2027" },` satırını şununla değiştir:
      `Offering = new CourseOffering { Id = 1, Course = new Course { Id = 1, CourseCode = "BIL301", CourseName = "Veri Yapıları ve Algoritmalar" }, Term = new AcademicTerm { AcademicYear = "2026-2027" } },`
    - Rapordaki `CourseId` iddiası varsa `OfferingId` yap.
  - `BuildTermEvaluation_MakeupRule...` testinde:
    - `var course = new Course { ... };` bloğunu şununla değiştir:
      `var offering = new CourseOffering { Id = 1, Course = new Course { Id = 1, CourseCode = "BIL301", CourseName = "Veri Yapıları ve Algoritmalar" }, Term = new AcademicTerm { AcademicYear = "2026-2027" } };`
    - Üç `CourseId = 1,` ifadesini `OfferingId = 1,` yap.
    - Çağrıyı `BuildTermEvaluation(offering, ...)` olarak değiştir.
  - `InstructorCourseAccess_PreventsInstructorFromAccessingAnotherInstructorsCourse` testini ve `TestCurrentUser` iç sınıfını **sil**. Yerine Görev 13'teki kabul testi gelir.

- [x] **Step 9: `ExamScoringAndMatchingTests.cs`**
  - `DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance)` çağrılarını `DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" })` yap.
  - `var course = await _db.Courses.SingleAsync(c => c.CourseCode == "BIL301");` satırının altına şunu ekle:
    `var offering = await _db.CourseOfferings.SingleAsync(o => o.CourseId == course.Id);`
  - Dosyadaki `CourseId = course.Id,` ifadelerini `OfferingId = offering.Id,` yap.
  - Dönem değerlendirme çağrısı varsa (`GetTermEvaluationAsync(course.Id...`) `offering.Id` ile değiştir.

- [x] **Step 10: Tüm testleri çalıştır.**

Run: `dotnet test SelcukSDS.sln`
Expected: Test projesi derlenir. Uyarlanan eski testlerle Görev 1–2 testleri PASS olur.

Bir test başarısız olursa önce kök nedeni bul (`superpowers:systematic-debugging`). İddiayı gevşetme.

---

### Task 12: `AccessScopeService` ve `AuditLogger` testleri

**Files:**
- Test: `backend.tests/AccessScopeServiceTests.cs`

- [x] **Step 1: Testleri yaz.**

```csharp
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class AccessScopeServiceTests
{
    [Fact]
    public async Task Profile_combines_roles_and_ignores_revoked_assignments()
    {
        var f = await OrgFixture.CreateAsync();
        var revoked = await f.Db.OfferingStaff.SingleAsync(s => s.UserId == f.AssistantId && s.OfferingId == f.ClosedOfferingId);
        revoked.RevokedAt = DateTime.UtcNow;
        await f.Db.SaveChangesAsync();

        var profile = await new AccessScopeService(f.Db, new FakeCurrentUser(f.AssistantId)).GetProfileAsync();

        Assert.False(profile.IsFacultyManagement);
        Assert.Empty(profile.HeadOfDepartmentIds);
        Assert.Equal(StaffRole.Assistant, profile.OfferingRoles[f.ActiveOfferingId]);
        Assert.False(profile.OfferingRoles.ContainsKey(f.ClosedOfferingId));
    }

    [Fact]
    public async Task VisibleOfferings_are_scoped_per_role()
    {
        var f = await OrgFixture.CreateAsync();

        async Task<List<int>> VisibleFor(int userId) =>
            await (await new AccessScopeService(f.Db, new FakeCurrentUser(userId)).VisibleOfferingsAsync()).Select(o => o.Id).ToListAsync();

        Assert.Equal(4, (await VisibleFor(f.DeanId)).Count);
        Assert.Equal(new[] { f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId }.Order(), (await VisibleFor(f.HeadBmId)).Order());
        Assert.Equal(new[] { f.EemOfferingId }, await VisibleFor(f.HeadEemId));
        Assert.Empty(await VisibleFor(f.OutsiderId));
    }

    [Fact]
    public async Task ExamContext_returns_department_and_term_status()
    {
        var f = await OrgFixture.CreateAsync();
        var service = new AccessScopeService(f.Db, new FakeCurrentUser(f.DeanId));

        var ctx = await service.GetExamContextAsync(f.ClosedExamId);

        Assert.Equal(new OfferingContext(f.ClosedOfferingId, f.BmId, TermStatus.Closed), ctx);
        Assert.Null(await service.GetExamContextAsync(999_999));
    }

    [Fact]
    public async Task AuditLogger_row_is_saved_with_the_business_change()
    {
        var f = await OrgFixture.CreateAsync();
        var audit = new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId));
        var user = await f.Db.Users.SingleAsync(u => u.Id == f.OutsiderId);

        user.FullName = "Değişti";
        audit.Record(AuditActions.UserUpdated, "User", user.Id, oldValues: new { FullName = "outsider" },
            newValues: new { user.FullName }, reason: "  test  ", departmentId: f.BmId);
        await f.Db.SaveChangesAsync();

        var row = await f.Db.AuditLogs.SingleAsync();
        Assert.Equal(f.DeanId, row.ActorUserId);
        Assert.Equal(f.OutsiderId.ToString(), row.EntityId);
        Assert.Equal(f.BmId, row.DepartmentId);
        Assert.Equal("test", row.Reason);
        Assert.Contains("\"fullName\":\"outsider\"", row.OldValuesJson);
        Assert.Contains("Değişti", row.NewValuesJson);
    }
}
```

- [x] **Step 2: Çalıştır.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter AccessScopeServiceTests`
Expected: PASS. Başarısızsa kök nedeni düzelt.

---

### Task 13: Kapsam filtresi ve kabul kriteri testleri (Yönerge §8)

**Files:**
- Test: `backend.tests/ScopeAuthorizationFilterTests.cs`
- Test: `backend.tests/AcceptanceCriteriaTests.cs`

- [x] **Step 1: `ScopeAuthorizationFilterTests.cs`**

Endpoint taraması ve fail-closed davranışı:

```csharp
using System.Reflection;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class ScopeAuthorizationFilterTests
{
    private sealed class StubAccess(AccessProfile profile, OfferingContext? context) : IAccessScopeService
    {
        public Task<AccessProfile> GetProfileAsync(CancellationToken ct = default) => Task.FromResult(profile);
        public Task<bool> CanAsync(Permission p, AccessTarget t, CancellationToken ct = default) => Task.FromResult(AccessRules.IsAllowed(profile, p, t));
        public Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default) => Task.FromResult(context);
        public Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default) => Task.FromResult(context);
        public Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    private const int Dept = 1;
    private const int Off = 10;

    private static AccessProfile Outsider() => new(1, false, new HashSet<int>(), new Dictionary<int, StaffRole>());

    /// <summary>Dekanlık + bölüm başkanı + sorumlu: her yazma iznine Aktif dönemde sahip olan kullanıcı.</summary>
    private static AccessProfile Everything() =>
        new(1, true, new HashSet<int> { Dept }, new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible });

    public static IEnumerable<object[]> Actions() =>
        FilterHarness.ScopedActions().Select(m => new object[] { m.DeclaringType!.Name, m.Name });

    private static MethodInfo Find(string controller, string action) =>
        FilterHarness.ScopedActions().Single(m => m.DeclaringType!.Name == controller && m.Name == action);

    [Fact]
    public void Sweep_finds_exam_and_offering_endpoints()
    {
        var names = FilterHarness.ScopedActions().Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToList();
        Assert.Contains("ExamController.UploadFiles", names);
        Assert.Contains("OfferingsController.AddAssistant", names);
        Assert.True(names.Count >= 25, $"Beklenenden az kapsamlı uç bulundu: {names.Count}");
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task Unassigned_user_gets_404_on_every_scoped_endpoint(string controller, string action)
    {
        var access = new StubAccess(Outsider(), new OfferingContext(Off, Dept, TermStatus.Active));
        var result = await FilterHarness.RunAsync(access, Find(controller, action), 1);
        Assert.Equal(404, FilterHarness.StatusOf(result));
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task Archived_term_rejects_every_write_with_TERM_LOCKED(string controller, string action)
    {
        var method = Find(controller, action);
        var access = new StubAccess(Everything(), new OfferingContext(Off, Dept, TermStatus.Archived));
        var result = await FilterHarness.RunAsync(access, method, 1);

        if (FilterHarness.HttpMethodOf(method) is "GET" or "HEAD")
        {
            Assert.Null(result);
        }
        else
        {
            Assert.Equal(409, FilterHarness.StatusOf(result));
            Assert.Equal("TERM_LOCKED", FilterHarness.CodeOf(result));
        }
    }

    [Fact]
    public async Task Missing_record_returns_404()
    {
        var access = new StubAccess(Everything(), context: null);
        var result = await FilterHarness.RunAsync(access, Find("ExamController", "Get"), 1);
        Assert.Equal(404, FilterHarness.StatusOf(result));
    }

    [Fact]
    public async Task Viewer_without_staff_role_gets_403_on_write()
    {
        var headOnly = new AccessProfile(1, false, new HashSet<int> { Dept }, new Dictionary<int, StaffRole>());
        var access = new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Active));

        Assert.Null(await FilterHarness.RunAsync(access, Find("ExamController", "Get"), 1));
        var write = await FilterHarness.RunAsync(access, Find("ExamController", "UploadFiles"), 1);
        Assert.Equal(403, FilterHarness.StatusOf(write));
        Assert.Equal("FORBIDDEN_SCOPE", FilterHarness.CodeOf(write));
    }
}
```

> Not: `ExamController` içindeki sınav dosyası yükleme action'ının adı `UploadFiles` değilse, `Sweep_finds_exam_and_offering_endpoints` ve `Viewer_without_staff_role_gets_403_on_write` testlerinde gerçek adı kullan: `grep -n "upload-files" -A2 backend/Controllers/ExamController.cs`.

- [x] **Step 2: `AcceptanceCriteriaTests.cs`**

Gerçek `AccessScopeService`, `OrgFixture` ve controller'larla çalışır:

```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Yönerge §8 kabul kriterleri: test adları kriterlerle birebir.</summary>
public class AcceptanceCriteriaTests
{
    private static AccessScopeService AccessFor(OrgFixture f, int userId) => new(f.Db, new FakeCurrentUser(userId));

    private static System.Reflection.MethodInfo Action(string controller, string action) =>
        FilterHarness.ScopedActions().Single(m => m.DeclaringType!.Name == controller && m.Name == action);

    private static OfferingsController Offerings(OrgFixture f, int userId) => new(
        f.Db, AccessFor(f, userId), new FakeCurrentUser(userId), new AuditLogger(f.Db, new FakeCurrentUser(userId)),
        new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
        NullLogger<OfferingsController>.Instance);

    [Fact]
    public async Task Instructor_cannot_access_another_instructors_offering()
    {
        var f = await OrgFixture.CreateAsync();

        var ownExam = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "Get"), f.ActiveExamId);
        var otherExam = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "Get"), f.EemExamId);
        var otherOffering = await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("OfferingsController", "Get"), f.EemOfferingId);

        Assert.Null(ownExam);
        Assert.Equal(404, FilterHarness.StatusOf(otherExam));
        Assert.Equal(404, FilterHarness.StatusOf(otherOffering));
    }

    [Fact]
    public async Task DepartmentHead_cannot_access_other_department()
    {
        var f = await OrgFixture.CreateAsync();
        var access = AccessFor(f, f.HeadBmId);

        Assert.Null(await FilterHarness.RunAsync(access, Action("OfferingsController", "Get"), f.ActiveOfferingId));
        Assert.Equal(404, FilterHarness.StatusOf(await FilterHarness.RunAsync(access, Action("OfferingsController", "Get"), f.EemOfferingId)));

        var users = new UsersController(f.Db, access, new TemporaryPasswordService(new BCryptPasswordHasher(4)),
            new AuditLogger(f.Db, new FakeCurrentUser(f.HeadBmId)), new FakeCurrentUser(f.HeadBmId));
        var list = Assert.IsType<OkObjectResult>((await users.List(CancellationToken.None)).Result);
        var visible = Assert.IsAssignableFrom<IReadOnlyList<UserDto>>(list.Value);
        Assert.DoesNotContain(visible, u => u.HomeDepartmentId == f.EemId);

        var create = await users.Create(new SaveUserRequest
        {
            PersonnelId = "X1", FullName = "Yeni", Email = "yeni@selcuk.edu.tr", HomeDepartmentId = f.EemId
        }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(create.Result).StatusCode);
    }

    [Fact]
    public async Task Responsible_can_assign_and_revoke_assistant()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Offerings(f, f.ResponsibleId);

        var added = await controller.AddAssistant(f.ActiveOfferingId, new AssignStaffRequest { UserId = f.OutsiderId }, CancellationToken.None);
        var dto = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(added.Result).Value);
        var staff = Assert.Single(dto.Staff, s => s.UserId == f.OutsiderId);
        Assert.Equal(StaffRole.Assistant, staff.Role);

        var nowAllowed = await FilterHarness.RunAsync(AccessFor(f, f.OutsiderId), Action("ExamController", "Get"), f.ActiveExamId);
        Assert.Null(nowAllowed);

        var removed = await controller.RemoveAssistant(f.ActiveOfferingId, staff.Id, CancellationToken.None);
        Assert.IsType<OkObjectResult>(removed.Result);

        var revokedAccess = await FilterHarness.RunAsync(AccessFor(f, f.OutsiderId), Action("ExamController", "Get"), f.ActiveExamId);
        Assert.Equal(404, FilterHarness.StatusOf(revokedAccess));

        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffAssigned || a.Action == AuditActions.StaffRevoked));
    }

    [Fact]
    public async Task Assistant_cannot_assign_another_assistant()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await FilterHarness.RunAsync(AccessFor(f, f.AssistantId), Action("OfferingsController", "AddAssistant"), f.ActiveOfferingId);
        Assert.Equal(403, FilterHarness.StatusOf(result));
    }

    [Fact]
    public async Task Assistant_cannot_change_department_or_faculty_settings()
    {
        var f = await OrgFixture.CreateAsync();
        var profile = await AccessFor(f, f.AssistantId).GetProfileAsync();
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageDepartments, new AccessTarget(f.BmId)));
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageFacultySettings, new AccessTarget()));
        Assert.False(AccessRules.IsAllowed(profile, Permission.ManageCatalogCourses, new AccessTarget(f.BmId)));

        // Faculty settings endpoints are protected by the FacultyManagement policy (fm claim), which assistants never get.
        foreach (var type in new[] { typeof(DepartmentsController), typeof(GradingRulesController), typeof(OpticalSettingsController), typeof(TermsController) })
        {
            var writes = type.GetMethods().Where(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute), true)
                .Cast<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any(a => !a.HttpMethods.Contains("GET")));
            Assert.All(writes, m => Assert.Contains(
                m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
                    .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>(),
                a => a.Policy == Policies.FacultyManagement));
        }

        Assert.Contains(typeof(RoleAssignmentsController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>(), a => a.Policy == Policies.FacultyManagement);
    }

    [Fact]
    public async Task Archived_term_rejects_all_writes()
    {
        var f = await OrgFixture.CreateAsync();
        var access = AccessFor(f, f.ResponsibleId);
        foreach (var action in FilterHarness.ScopedActions().Where(m => m.DeclaringType!.Name == "ExamController" && FilterHarness.HttpMethodOf(m) != "GET"))
        {
            var result = await FilterHarness.RunAsync(access, action, f.ArchivedExamId);
            Assert.Equal(409, FilterHarness.StatusOf(result));
        }
    }

    [Fact]
    public async Task Closed_term_requires_reason_for_score_correction()
    {
        var f = await OrgFixture.CreateAsync();
        var update = Action("ExamController", "UpdateStudentScore");

        Assert.Null(await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), update, f.ClosedExamId));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(AccessFor(f, f.AssistantId), update, f.ClosedExamId)));
        Assert.Equal(409, FilterHarness.StatusOf(await FilterHarness.RunAsync(AccessFor(f, f.ResponsibleId), Action("ExamController", "UploadFiles"), f.ClosedExamId)));

        var controller = new ExamController(
            f.Db,
            new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
            new MatchingService(f.Db, NullLogger<MatchingService>.Instance),
            new AuditLogger(f.Db, new FakeCurrentUser(f.ResponsibleId)),
            NullLogger<ExamController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.Items[ScopeAuthorizationFilter.ContextItemKey] = new OfferingContext(f.ClosedOfferingId, f.BmId, TermStatus.Closed);

        var noReason = await controller.UpdateStudentScore(f.ClosedExamId, 1, new UpdateStudentScoreRequest { BonusScore = 5 }, CancellationToken.None);
        var problem = Assert.IsType<ObjectResult>(noReason.Result);
        Assert.Equal(400, problem.StatusCode);
        Assert.Equal(0, await f.Db.AuditLogs.CountAsync());
    }
}
```

> Not: `FilterHarness.RunAsync` HTTP metodunu action'ın attribute'undan alır. `UploadFiles` adı farklıysa Görev 13 Step 1'deki notu uygula.

- [x] **Step 3: Çalıştır.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter "ScopeAuthorizationFilterTests|AcceptanceCriteriaTests"`
Expected: PASS.

---

### Task 14: Organizasyon controller testleri

**Files:**
- Test: `backend.tests/OrganizationControllersTests.cs`

- [x] **Step 1: Testleri yaz.**

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class OrganizationControllersTests
{
    private static TermsController Terms(OrgFixture f) => new(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId)));

    private static RoleAssignmentsController Roles(OrgFixture f, int actorId) =>
        new(f.Db, new FakeCurrentUser(actorId), new AuditLogger(f.Db, new FakeCurrentUser(actorId)));

    [Fact]
    public async Task Term_lifecycle_moves_forward_only_and_is_audited()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Terms(f);

        var created = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2027-2028", Season = TermSeason.Fall,
            StartDate = new DateOnly(2027, 9, 20), EndDate = new DateOnly(2028, 1, 28)
        }, CancellationToken.None);
        var term = Assert.IsType<TermDto>(Assert.IsType<OkObjectResult>(created.Result).Value);
        Assert.Equal(TermStatus.Draft, term.Status);
        Assert.Equal("2027-2028 Güz", term.Label);

        foreach (var expected in new[] { TermStatus.Active, TermStatus.Closed, TermStatus.Archived })
        {
            var advanced = await controller.Advance(term.Id, CancellationToken.None);
            Assert.Equal(expected, Assert.IsType<TermDto>(Assert.IsType<OkObjectResult>(advanced.Result).Value).Status);
        }

        var locked = await controller.Advance(term.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(locked.Result).StatusCode);
        Assert.Equal(3, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.TermStatusChanged));
    }

    [Fact]
    public async Task Term_create_rejects_duplicate_and_bad_dates()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Terms(f);

        var duplicate = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2026-2027", Season = TermSeason.Fall, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 1)
        }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(duplicate.Result).StatusCode);

        var badDates = await controller.Create(new CreateTermRequest
        {
            AcademicYear = "2028-2029", Season = TermSeason.Fall, StartDate = new DateOnly(2028, 9, 1), EndDate = new DateOnly(2028, 8, 1)
        }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badDates.Result).StatusCode);
    }

    [Fact]
    public async Task Department_can_have_only_one_active_head_and_assignment_renews_stamp()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Roles(f, f.DeanId);

        var second = await controller.Assign(new AssignRoleRequest { UserId = f.OutsiderId, Role = OrgRole.DepartmentHead, DepartmentId = f.BmId }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(second.Result).StatusCode);

        var current = await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.HeadBmId);
        Assert.IsType<OkObjectResult>((await controller.Revoke(current.Id, CancellationToken.None)).Result);

        var stampBefore = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp;
        var assigned = await controller.Assign(new AssignRoleRequest { UserId = f.OutsiderId, Role = OrgRole.DepartmentHead, DepartmentId = f.BmId }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(assigned.Result);
        Assert.NotEqual(stampBefore, (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp);
    }

    [Fact]
    public async Task Last_dean_and_own_role_cannot_be_revoked()
    {
        var f = await OrgFixture.CreateAsync();
        var deanRole = await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.DeanId);

        var self = await Roles(f, f.DeanId).Revoke(deanRole.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(self.Result).StatusCode);

        var byOther = await Roles(f, f.HeadBmId).Revoke(deanRole.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(byOther.Result).StatusCode);
    }
}
```

- [x] **Step 2: Çalıştır.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter OrganizationControllersTests`
Expected: PASS.

---

### Task 15: Kullanıcı, şifre talebi ve ders açılışı controller testleri

**Files:**
- Test: `backend.tests/UsersAndOfferingsControllersTests.cs`

- [x] **Step 1: Testleri yaz.**

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class UsersAndOfferingsControllersTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    private UsersController Users(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private PasswordResetsController Resets(OrgFixture f, int actorId) => new(
        f.Db,
        new PasswordResetService(f.Db, new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(actorId)), NullLogger<PasswordResetService>.Instance),
        new AccessScopeService(f.Db, new FakeCurrentUser(actorId)),
        new FakeCurrentUser(actorId));

    private static OfferingsController Offerings(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)),
        new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
        NullLogger<OfferingsController>.Instance);

    [Fact]
    public async Task Head_creates_user_in_own_department_with_one_time_temporary_password()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Users(f, f.HeadBmId).Create(new SaveUserRequest
        {
            PersonnelId = "30001", FullName = "Yeni Hoca", Email = "Yeni@Selcuk.edu.tr", HomeDepartmentId = f.BmId
        }, CancellationToken.None);

        var created = Assert.IsType<CreateUserResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
        Assert.Equal("yeni@selcuk.edu.tr", created.User.Email);
        Assert.True(created.User.MustChangePassword);
        Assert.Null(PasswordRules.Validate(created.TemporaryPassword));

        var stored = await f.Db.Users.SingleAsync(u => u.Id == created.User.Id);
        Assert.True(_hasher.Verify(created.TemporaryPassword, stored.PasswordHash));
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.UserCreated).ToListAsync());
    }

    [Fact]
    public async Task Instructor_without_org_role_cannot_list_users()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Users(f, f.ResponsibleId).List(CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Cannot_deactivate_self_and_deactivation_renews_stamp()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = Users(f, f.HeadBmId);

        var self = await controller.Deactivate(f.HeadBmId, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(self.Result).StatusCode);

        var before = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId)).SecurityStamp;
        Assert.IsType<OkObjectResult>((await controller.Deactivate(f.OutsiderId, CancellationToken.None)).Result);
        var after = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.OutsiderId);
        Assert.False(after.IsActive);
        Assert.NotEqual(before, after.SecurityStamp);
    }

    [Fact]
    public async Task Password_reset_request_goes_to_head_of_users_department()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.PasswordResetRequests.Add(new PasswordResetRequest { UserId = f.ResponsibleId });
        await f.Db.SaveChangesAsync();
        var requestId = (await f.Db.PasswordResetRequests.SingleAsync()).Id;

        var eemList = await Resets(f, f.HeadEemId).List(PasswordResetStatus.Pending, CancellationToken.None);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(Assert.IsType<OkObjectResult>(eemList.Result).Value));

        var eemApprove = await Resets(f, f.HeadEemId).Approve(requestId, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(eemApprove.Result).StatusCode);

        var bmApprove = await Resets(f, f.HeadBmId).Approve(requestId, CancellationToken.None);
        var approval = Assert.IsType<PasswordResetApprovalResponse>(Assert.IsType<OkObjectResult>(bmApprove.Result).Value);
        Assert.False(string.IsNullOrWhiteSpace(approval.TemporaryPassword));
    }

    [Fact]
    public async Task Head_creates_offering_and_assigns_responsible_but_not_in_closed_term()
    {
        var f = await OrgFixture.CreateAsync();
        var course = new Course { DepartmentId = f.BmId, CourseCode = "BIL401", CourseName = "Yapay Zeka" };
        f.Db.Courses.Add(course);
        await f.Db.SaveChangesAsync();

        var closedTermId = await f.Db.AcademicTerms.Where(t => t.Status == TermStatus.Closed).Select(t => t.Id).SingleAsync();
        var closed = await Offerings(f, f.HeadBmId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = closedTermId }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(closed.Result).StatusCode);

        var created = await Offerings(f, f.HeadBmId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = f.ActiveTermId }, CancellationToken.None);
        var offering = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(created.Result).Value);

        var added = await Offerings(f, f.HeadBmId).AddResponsible(offering.Id, new AssignStaffRequest { UserId = f.OutsiderId }, CancellationToken.None);
        var withStaff = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(added.Result).Value);
        Assert.Contains(withStaff.Staff, s => s.UserId == f.OutsiderId && s.Role == StaffRole.Responsible);

        var eemHead = await Offerings(f, f.HeadEemId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = f.ActiveTermId }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(eemHead.Result).StatusCode);
    }

    [Fact]
    public async Task Last_responsible_cannot_be_removed()
    {
        var f = await OrgFixture.CreateAsync();
        var staffId = await f.Db.OfferingStaff
            .Where(s => s.OfferingId == f.ActiveOfferingId && s.Role == StaffRole.Responsible)
            .Select(s => s.Id).SingleAsync();

        var result = await Offerings(f, f.HeadBmId).RemoveResponsible(f.ActiveOfferingId, staffId, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Offering_list_mine_returns_only_assigned_offerings()
    {
        var f = await OrgFixture.CreateAsync();
        var result = await Offerings(f, f.HeadBmId).List(termId: null, mine: true, CancellationToken.None);
        var items = Assert.IsAssignableFrom<IReadOnlyList<OfferingDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Empty(items);

        var all = await Offerings(f, f.HeadBmId).List(termId: f.ActiveTermId, mine: false, CancellationToken.None);
        var allItems = Assert.IsAssignableFrom<IReadOnlyList<OfferingDto>>(Assert.IsType<OkObjectResult>(all.Result).Value);
        Assert.Equal(new[] { f.ActiveOfferingId }, allItems.Select(o => o.Id));
    }
}
```

- [x] **Step 2: Çalıştır.**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter UsersAndOfferingsControllersTests`
Expected: PASS.

---

### Task 16: Tam doğrulama

- [x] **Step 1: Tüm backend testleri.**

Run: `dotnet test SelcukSDS.sln`
Expected: 0 başarısız. Sayı, başlangıçtaki 118'den farklı olacaktır; silinen ve eklenen testleri raporda belirt.

- [x] **Step 2: Release build** (CI ile aynı). Run: `dotnet build SelcukSDS.sln --configuration Release`. Expected: 0 hata.

- [x] **Step 3: Uygulamayı InMemory modunda başlat ve uçları dene.**

Development ortamında Postgres yoksa uygulama InMemory'ye düşer.

Uygulamayı başlat:
```
dotnet run --project backend/SelcukSDS.Api.csproj --urls http://localhost:5080
```

Ayrı bir kabukta:
```
curl -s http://localhost:5080/api/health
curl -s -X POST http://localhost:5080/api/auth/login -H "Content-Type: application/json" -d "{\"email\":\"ogretim@selcuk.edu.tr\",\"password\":\"<Seed__DemoPassword>\"}"
```

Expected:
- `status: ok` döner.
- Login yanıtında `token` ve `user.isFacultyManagement=false` bulunur.

Dönen token ile şunları çağır:
- `GET /api/me/profile`: `headOfDepartments` içinde BM ve 2 offering beklenir.
- `GET /api/offerings?mine=true`: BIL301 beklenir.
- `GET /api/audit-logs`: 200 beklenir.

Sonra uygulamayı durdur.

- [x] **Step 4: (Docker varsa) Postgres migration doğrulaması.**

Docker yoksa bu adımı atla ve raporda belirt.

```
docker compose up -d postgres
dotnet ef database update --project backend/SelcukSDS.Api.csproj
```
Expected: `Done.`

- [x] **Step 5: Kullanıcıya rapor.**
  - Test sayıları: önce ve sonra.
  - Atlanan adımlar.
  - Frontend'in Plan 1B uygulanana kadar yeni API ile uyumsuz olduğu.
