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

        Department bm = null!;
        foreach (var (code, name, programId) in TechnologyDepartments)
        {
            var dept = await EnsureDepartmentAsync(db, faculty.Id, code, name, programId, ct);
            if (code == "BM") bm = dept;
        }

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
                IssueInitialPassword(dean, hasher, logger, options, "Dekanlık");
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

        if (!options.Demo)
        {
            await EnsureInitialDepartmentHeadAsync(db, hasher, logger, options, faculty, dean, ct);
        }

        await EnsureInitialSystemAdminAsync(db, hasher, logger, options, ct);

        if (options.Demo)
        {
            await SeedDemoAsync(db, hasher, logger, options.DemoPassword!, faculty, bm, dean, ct);
        }
    }

    /// <summary>
    /// Canlı kurulumda ilk Bölüm Başkanı hesabı: geçici şifreyle oluşturulur, ilk girişte şifre değiştirmek zorunludur.
    /// Bölümde zaten etkin bir başkan varsa ya da e-posta boşsa hiçbir şey yapmaz.
    /// </summary>
    private static async Task EnsureInitialDepartmentHeadAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, Faculty faculty, User dean, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.InitialDepartmentHeadEmail)) return;
        var email = options.InitialDepartmentHeadEmail.Trim().ToLowerInvariant();

        var dept = await db.Departments.FirstOrDefaultAsync(d => d.FacultyId == faculty.Id && d.Code == options.InitialDepartmentCode, ct);
        if (dept is null)
        {
            logger.LogWarning("Seed:InitialDepartmentCode '{Code}' bulunamadı; ilk Bölüm Başkanı oluşturulmadı.", options.InitialDepartmentCode);
            return;
        }

        if (await db.Users.AnyAsync(u => u.Email == email, ct)) return;
        if (await db.UserRoleAssignments.AnyAsync(a => a.DepartmentId == dept.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct)) return;

        var head = new User
        {
            Email = email,
            PersonnelId = "10002",
            FullName = options.InitialDepartmentHeadName,
            HomeDepartmentId = dept.Id
        };
        IssueInitialPassword(head, hasher, logger, options, $"Bölüm Başkanı ({dept.Code})");
        db.Users.Add(head);
        await db.SaveChangesAsync(ct);
        db.UserRoleAssignments.Add(new UserRoleAssignment
        {
            UserId = head.Id, Role = OrgRole.DepartmentHead, DepartmentId = dept.Id, AssignedById = dean.Id
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// İlk Sistem Admini hesabı (madde 12). Sistemde hiç sistem admini yoksa oluşturulur; akademik rol verilmez.
    /// Demo kurulumda demo şifresiyle, canlı kurulumda geçici şifreyle açılır.
    /// </summary>
    private static async Task EnsureInitialSystemAdminAsync(
        AppDbContext db, IPasswordHasher hasher, ILogger logger, SeedOptions options, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.InitialSystemAdminEmail)) return;
        if (await db.Users.AnyAsync(u => u.IsSystemAdmin, ct)) return;
        var email = options.InitialSystemAdminEmail.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct)) return;

        var admin = new User { Email = email, PersonnelId = "10000", FullName = "Bilgi İşlem Yöneticisi", IsSystemAdmin = true };
        if (await db.Users.AnyAsync(u => u.PersonnelId == admin.PersonnelId, ct)) admin.PersonnelId = "SYS-ADMIN";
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

        // One demo head per other Technology department, so each can start its own term from Bologna.
        var personnelNo = 12346;
        foreach (var (code, name, _) in TechnologyDepartments.Where(d => d.Code != "BM"))
        {
            var dept = await db.Departments.FirstAsync(d => d.FacultyId == faculty.Id && d.Code == code, ct);
            var deptHead = await EnsureDemoUserAsync(db, hasher, password, $"{code.ToLowerInvariant()}.baskan@selcuk.edu.tr",
                (personnelNo++).ToString(System.Globalization.CultureInfo.InvariantCulture), $"Demo Bölüm Başkanı ({name})", "Prof. Dr.", dept.Id, ct);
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

    private static async Task<Department> EnsureDepartmentAsync(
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

            return dept;
        }

        dept = new Department { FacultyId = facultyId, Code = code, Name = name, BolognaProgramId = bolognaProgramId };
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
