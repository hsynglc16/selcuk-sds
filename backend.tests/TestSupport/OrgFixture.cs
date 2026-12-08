using Microsoft.EntityFrameworkCore.Diagnostics;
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
    public AppDbContext Db { get; private init; } = null!;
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

    public static async Task<OrgFixture> CreateAsync(params IInterceptor[] interceptors)
    {
        var f = new OrgFixture { Db = TestDb.Create(interceptors) };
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
