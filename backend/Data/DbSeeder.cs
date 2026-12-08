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
