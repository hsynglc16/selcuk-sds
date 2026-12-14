using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Data;

/// <summary>Idempotent başlangıç verisi. Her açılışta güvenle çalıştırılabilir.</summary>
public static class DbSeeder
{
    public const string FacultyCode = "TEKNOLOJI";
    /// <summary>Teknoloji Fakültesi dekanı (selcuk.edu.tr telefon rehberi, görev: Dekan).</summary>
    public const string DeanEmail = "hkahramanli@selcuk.edu.tr";
    public const string DeanName = "Humar Kahramanlı Örnek";
    public const string DeanTitle = "Prof. Dr.";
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
        var facultyCreated = faculty is null;
        if (faculty is null)
        {
            faculty = new Faculty { Code = FacultyCode, Name = "Teknoloji Fakültesi" };
            db.Faculties.Add(faculty);
            await db.SaveChangesAsync(ct);
        }

        Department bm = null!;
        var createdDepartments = new List<Department>();
        foreach (var (code, name, programId) in TechnologyDepartments)
        {
            var (dept, created) = await EnsureDepartmentAsync(db, faculty.Id, code, name, programId, ct);
            if (created) createdDepartments.Add(dept);
            if (code == "BM") bm = dept;
        }

        // Outside demo mode the dean and heads are opened only in the run that creates the organisation, so an account
        // the System Admin deletes later does not come back on the next start.
        var dean = options.Demo
            ? await EnsureDemoDeanAsync(db, hasher, options.DemoPassword!, faculty, ct)
            : await EnsureInitialDeanAsync(db, hasher, logger, options, faculty, facultyCreated || createdDepartments.Count > 0, ct);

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

        if (!options.Demo && options.InitialDepartmentHeads && dean is not null)
        {
            await EnsureInitialDepartmentHeadsAsync(db, hasher, logger, options, createdDepartments, dean, ct);
        }

        await EnsureInitialSystemAdminAsync(db, hasher, logger, options, ct);

        if (options.Demo)
        {
            await SeedDemoAsync(db, hasher, logger, options.DemoPassword!, faculty, bm, dean!, ct);
        }
    }

    /// <summary>
    /// Department heads opened with the organisation: real heads from the selcuk.edu.tr phone directory (duty "Bölüm
    /// Başkanı"); departments whose head the directory does not list get a role account to be updated later.
    /// </summary>
    internal static readonly (string Code, string Email, string FullName, string? Title)[] InitialDepartmentHeads =
    [
        ("BM", "basciftci@selcuk.edu.tr", "Fatih Başçiftçi", "Prof. Dr."),
        ("EEM", "isaritas@selcuk.edu.tr", "İsmail Sarıtaş", "Prof. Dr."),
        ("MM", "mm.baskan@selcuk.edu.tr", "Makine Mühendisliği Bölüm Başkanı", null),
        ("MEK", "mek.baskan@selcuk.edu.tr", "Mekatronik Mühendisliği Bölüm Başkanı", null),
        ("MMM", "mmm.baskan@selcuk.edu.tr", "Metalurji ve Malzeme Mühendisliği Bölüm Başkanı", null)
    ];

    /// <summary>
    /// The faculty's Dekanlık account: an existing active one is kept; otherwise it is opened (temporary password,
    /// change forced on first login) only when <paramref name="seedStaff"/> is true. null: no dean and none opened.
    /// </summary>
    private static async Task<User?> EnsureInitialDeanAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, Faculty faculty, bool seedStaff, CancellationToken ct)
    {
        var current = await db.UserRoleAssignments
            .Where(a => a.Role == OrgRole.FacultyManagement && a.RevokedAt == null)
            .OrderBy(a => a.Id)
            .Select(a => a.User)
            .FirstOrDefaultAsync(ct);
        if (current is not null || !seedStaff) return current;

        var dean = await db.Users.FirstOrDefaultAsync(u => u.Email == DeanEmail, ct);
        if (dean is null)
        {
            dean = new User { Email = DeanEmail, FullName = DeanName, Title = DeanTitle };
            IssueInitialPassword(dean, hasher, logger, options, "Dekanlık");
            db.Users.Add(dean);
            await db.SaveChangesAsync(ct);
        }

        db.UserRoleAssignments.Add(new UserRoleAssignment
        {
            UserId = dean.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty.Id, AssignedById = dean.Id
        });
        await db.SaveChangesAsync(ct);
        return dean;
    }

    /// <summary>Demo mode: the dean account with the shared demo password (created once, by e-mail).</summary>
    private static async Task<User> EnsureDemoDeanAsync(
        AppDbContext db, IPasswordHasher hasher, string password, Faculty faculty, CancellationToken ct)
    {
        var dean = await db.Users.FirstOrDefaultAsync(u => u.Email == DeanEmail, ct);
        if (dean is not null) return dean;

        dean = new User { Email = DeanEmail, FullName = DeanName, Title = DeanTitle, PasswordHash = hasher.Hash(password) };
        db.Users.Add(dean);
        await db.SaveChangesAsync(ct);
        db.UserRoleAssignments.Add(new UserRoleAssignment
        {
            UserId = dean.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty.Id, AssignedById = dean.Id
        });
        await db.SaveChangesAsync(ct);
        return dean;
    }

    /// <summary>Opens the head of each newly created department (temporary password, change forced on first login).</summary>
    private static async Task EnsureInitialDepartmentHeadsAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, IReadOnlyList<Department> departments,
        User dean, CancellationToken ct)
    {
        foreach (var dept in departments)
        {
            var spec = InitialDepartmentHeads.FirstOrDefault(h => h.Code == dept.Code);
            if (spec.Code is null) continue;
            if (await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == dept.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
                continue;

            var head = await db.Users.FirstOrDefaultAsync(u => u.Email == spec.Email, ct);
            if (head is null)
            {
                head = new User { Email = spec.Email, FullName = spec.FullName, Title = spec.Title, HomeDepartmentId = dept.Id };
                IssueInitialPassword(head, hasher, logger, options, $"Bölüm Başkanı ({dept.Code})");
                db.Users.Add(head);
                await db.SaveChangesAsync(ct);
            }

            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = head.Id, Role = OrgRole.DepartmentHead, DepartmentId = dept.Id, AssignedById = dean.Id
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task EnsureInitialSystemAdminAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.InitialSystemAdminEmail)) return;
        if (await db.Users.AnyAsync(u => u.IsSystemAdmin, ct)) return;
        var email = options.InitialSystemAdminEmail.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct)) return;

        var admin = new User { Email = email, FullName = "Bilgi İşlem Yöneticisi", IsSystemAdmin = true };
        if (options.Demo)
        {
            admin.PasswordHash = hasher.Hash(options.DemoPassword!);
        }
        else
        {
            IssueInitialPassword(admin, hasher, logger, options, "Sistem Admini");
        }

        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// İlk hesaplara geçici şifre verir. Şifre ortamdan (Seed__InitialPassword) gelirse o kullanılır, yoksa üretilip
    /// bir kez log'a yazılır. Kurulum hesapları süreye bağlı değildir ama ilk girişte değiştirilmek zorundadır.
    /// </summary>
    private static void IssueInitialPassword(User user, IPasswordHasher hasher, ILogger logger, SeedOptions options, string roleLabel)
    {
        if (!string.IsNullOrWhiteSpace(options.InitialPassword))
        {
            user.PasswordHash = hasher.Hash(options.InitialPassword);
            user.MustChangePassword = true;
            user.SecurityStamp = SecurityStamps.New();
            logger.LogWarning("İlk {Role} hesabı oluşturuldu: {Email}. Geçici şifre Seed__InitialPassword değeridir; ilk girişte değiştirilmelidir.",
                roleLabel, user.Email);
        }
        else
        {
            var temporary = new TemporaryPasswordService(hasher).IssueTo(user, DateTime.UtcNow);
            logger.LogWarning(
                "İlk {Role} hesabı oluşturuldu: {Email}. Geçici şifre (yalnızca bu kez gösterilir): {TemporaryPassword}",
                roleLabel, user.Email, temporary);
        }

        user.TempPasswordExpiresAt = null;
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

        var head = await EnsureDemoUserAsync(db, hasher, password, DepartmentHeadEmail, "Sunum Demo Öğretim Üyesi", "Doç. Dr.", bm.Id, ct);
        var ahmet = await EnsureDemoUserAsync(db, hasher, password, InstructorEmail, "Ahmet Yılmaz", "Dr. Öğr. Üyesi", bm.Id, ct);
        var zeynep = await EnsureDemoUserAsync(db, hasher, password, SecondInstructorEmail, "Zeynep Kaya", "Arş. Gör.", bm.Id, ct);

        if (!await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == bm.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
        {
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = head.Id, Role = OrgRole.DepartmentHead, DepartmentId = bm.Id, AssignedById = dean.Id
            });
        }

        // One demo head per other Technology department, so each can start its own term from Bologna.
        foreach (var (code, name, _) in TechnologyDepartments.Where(d => d.Code != "BM"))
        {
            var dept = await db.Departments.FirstAsync(d => d.FacultyId == faculty.Id && d.Code == code, ct);
            var deptHead = await EnsureDemoUserAsync(db, hasher, password, $"{code.ToLowerInvariant()}.baskan@selcuk.edu.tr",
                $"Demo Bölüm Başkanı ({name})", "Prof. Dr.", dept.Id, ct);
            if (!await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == dept.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
            {
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    UserId = deptHead.Id, Role = OrgRole.DepartmentHead, DepartmentId = dept.Id, AssignedById = dean.Id
                });
            }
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

    /// <summary>Technology Faculty departments and their program ids on bolognayeni.selcuk.edu.tr (/{id}/dersler).</summary>
    internal static readonly (string Code, string Name, string BolognaProgramId)[] TechnologyDepartments =
    [
        ("BM", "Bilgisayar Mühendisliği", "teknoloji_fakultesi-bilgisayar_muhendisligi"),
        ("EEM", "Elektrik-Elektronik Mühendisliği", "teknoloji_fakultesi-elektrikelektronik_muhendisligi"),
        ("MM", "Makine Mühendisliği", "teknoloji_fakultesi-makine_muhendisligi"),
        ("MEK", "Mekatronik Mühendisliği", "teknoloji_fakultesi-mekatronik_muhendisligi"),
        ("MMM", "Metalurji ve Malzeme Mühendisliği", "teknoloji_fakultesi-metalurji_ve_malzeme_muhendisligi")
    ];

    private static async Task<(Department Department, bool Created)> EnsureDepartmentAsync(
        AppDbContext db, int facultyId, string code, string name, string bolognaProgramId, CancellationToken ct)
    {
        var dept = await db.Departments.FirstOrDefaultAsync(d => d.FacultyId == facultyId && d.Code == code, ct);
        if (dept is not null)
        {
            // Fill a missing program id, or move an old bologna.selcuk.edu.tr id to the new site;
            // any other id set by Dekanlık is never overwritten.
            if (string.IsNullOrWhiteSpace(dept.BolognaProgramId) || BolognaPrograms.LegacyIds.ContainsKey(dept.BolognaProgramId))
            {
                dept.BolognaProgramId = string.IsNullOrWhiteSpace(dept.BolognaProgramId)
                    ? bolognaProgramId
                    : BolognaPrograms.Normalize(dept.BolognaProgramId);
                await db.SaveChangesAsync(ct);
            }

            return (dept, false);
        }

        dept = new Department { FacultyId = facultyId, Code = code, Name = name, BolognaProgramId = bolognaProgramId };
        db.Departments.Add(dept);
        await db.SaveChangesAsync(ct);
        return (dept, true);
    }

    private static async Task<User> EnsureDemoUserAsync(
        AppDbContext db, IPasswordHasher hasher, string password, string email,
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
