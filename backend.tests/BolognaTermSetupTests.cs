using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class BolognaTermSetupTests
{
    private static BolognaTermSetupController Controller(OrgFixture f, int actorId, FakeBolognaClient client, IStaffDirectory? directory = null)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(f.Db, user);
        return new BolognaTermSetupController(f.Db, new AccessScopeService(f.Db, user),
            new BolognaTermSetupService(f.Db, client, audit, user, new OutcomeSetService(f.Db, audit, user), new BCryptPasswordHasher(workFactor: 4),
                directory ?? new FakeStaffDirectory(), NullLogger<BolognaTermSetupService>.Instance));
    }

    [Fact]
    public async Task New_coordinator_gets_the_email_from_the_university_staff_directory()
    {
        var (f, client, _) = await ArrangeAsync();
        var directory = new FakeStaffDirectory(new StaffDirectoryEntry(
            "Dr. Öğr. Üyesi", "Sema Servi", "sservi@selcuk.edu.tr", "https://selcuk.edu.tr/icerik/personelbilgi/sservi", "Matematik", "Fen Fakültesi"));

        var result = Ok(await Controller(f, f.HeadBmId, client, directory).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467"] }, default));

        var item = Assert.Single(result.Results);
        Assert.True(item.UserCreated);
        Assert.True(item.Warning is null || !item.Warning.Contains("rehber"));
        var sema = await f.Db.Users.SingleAsync(u => u.FullName == "Sema Servi");
        Assert.Equal(("sservi@selcuk.edu.tr", false), (sema.Email, sema.EmailIsPlaceholder));
    }

    [Fact]
    public async Task Instructors_on_the_detail_page_join_the_offering_as_assistants_with_one_account_each()
    {
        var (f, client, esmaId) = await ArrangeAsync();
        client.Details["38467"] = FakeBolognaClient.DetailWithStaff(4, 0,
            [("Öğretim Elemanı", "ESMA ERYILMAZ DOĞAN"), ("Öğretim Elemanı", "AHMET YENİ"), ("Koordinatör", "SEMA SERVİ"), ("", "SEMA SERVİ")],
            "Türev alabilme");
        var directory = new FakeStaffDirectory(new StaffDirectoryEntry(
            "Doç. Dr.", "Ahmet Yeni", "ayeni@selcuk.edu.tr", null, "Bilgisayar Mühendisliği", "Teknoloji Fakültesi"));

        var result = Ok(await Controller(f, f.HeadBmId, client, directory).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467"] }, default));

        var item = Assert.Single(result.Results);
        Assert.Equal((TermSetupStatus.Created, "Sema Servi"), (item.Status, item.ResponsibleFullName));
        Assert.Equal(new[] { "Esma Eryılmaz Doğan", "Ahmet Yeni" }, item.AssistantFullNames);

        var staff = await f.Db.OfferingStaff.Where(s => s.OfferingId == item.OfferingId).ToListAsync();
        Assert.Equal(3, staff.Count);
        Assert.Contains(staff, s => s.UserId == esmaId && s.Role == StaffRole.Assistant);
        var ahmet = await f.Db.Users.SingleAsync(u => u.FullName == "Ahmet Yeni");
        Assert.Equal(("ayeni@selcuk.edu.tr", "Doç. Dr.", true), (ahmet.Email, ahmet.Title, ahmet.MustChangePassword));
        Assert.Contains(staff, s => s.UserId == ahmet.Id && s.Role == StaffRole.Assistant);
        Assert.Equal(1, await f.Db.Users.CountAsync(u => u.FullName == "Sema Servi"));
        Assert.Equal(3, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffAssigned));
        // Sema Servi is not in this directory: one placeholder e-mail, one warning.
        Assert.Contains("personel rehberinde bulunamadı", item.Warning);
        // The placeholder is flagged so no login credentials are ever e-mailed to it; directory addresses are not.
        Assert.True((await f.Db.Users.SingleAsync(u => u.FullName == "Sema Servi")).EmailIsPlaceholder);
        Assert.False(ahmet.EmailIsPlaceholder);
    }

    [Fact]
    public async Task Empty_list_coordinator_falls_back_to_the_detail_page_coordinator()
    {
        var (f, client, _) = await ArrangeAsync();
        client.ListHtml = FakeBolognaClient.ListWithCoordinators((1, "3301158", "LİNEER CEBİR", "60000", 6, true, ""));
        client.Details["60000"] = FakeBolognaClient.DetailWithStaff(3, 0, [("Koordinatör", "NURETTİN DOĞAN")], "Matris işlemleri yapar");

        var result = Ok(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["60000"] }, default));

        Assert.Equal("Nurettin Doğan", Assert.Single(result.Results).ResponsibleFullName);
    }

    [Fact]
    public async Task Coordinator_missing_from_the_directory_gets_a_placeholder_and_a_warning()
    {
        var (f, client, _) = await ArrangeAsync();

        var result = Ok(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467"] }, default));

        Assert.Contains("personel rehberinde bulunamadı", Assert.Single(result.Results).Warning);
    }

    private static (int Status, string? Code) Problem<T>(ActionResult<T> result)
    {
        var obj = Assert.IsType<ObjectResult>(result.Result);
        var problem = Assert.IsAssignableFrom<ProblemDetails>(obj.Value);
        return (obj.StatusCode!.Value, problem.Extensions.TryGetValue("code", out var code) ? code?.ToString() : null);
    }

    private static T Ok<T>(ActionResult<T> result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    /// <summary>BM with a program id, an existing "Esma Eryılmaz Doğan" and a Fall-term list (one even-semester course).</summary>
    private static async Task<(OrgFixture F, FakeBolognaClient Client, int EsmaId)> ArrangeAsync()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Departments.SingleAsync(d => d.Id == f.BmId)).BolognaProgramId = "bm";
        var esma = new User { Email = "esma@selcuk.edu.tr", PersonnelId = "ESMA", FullName = "Esma Eryılmaz Doğan", PasswordHash = "x", HomeDepartmentId = f.BmId };
        f.Db.Users.Add(esma);
        await f.Db.SaveChangesAsync();

        var client = new FakeBolognaClient
        {
            ListHtml = FakeBolognaClient.ListWithCoordinators(
                (1, "3301151", "MATEMATİK-1", "38467", 6, true, "DR. &#214;ĞRETİM &#220;YESİ SEMA  SERVİ"),
                (1, "3301152", "FİZİK-1", "32009", 6, true, "DO&#199;.DR. ESMA  ERYILMAZ DOĞAN"),
                (2, "3301252", "MATEMATİK-2", "40000", 6, true, "DR. ÖĞRETİM ÜYESİ SEMA SERVİ"),
                (3, "BIL301", "Veri Yapıları", "50000", 5, true, "PROF.DR. RESP"),
                (3, "3301351", "SAYISAL ANALİZ", "50001", 4, false, "DR. ÖĞRETİM ÜYESİ SEMA SERVİ"))
        };
        client.Details["38467"] = FakeBolognaClient.Detail(4, 0, "Türev alabilme", "İntegral alabilme");
        client.Details["32009"] = FakeBolognaClient.Detail(3, 2, "Kuvvet hesaplayabilme");
        client.Details["50001"] = FakeBolognaClient.Detail(3, 0, "Sayısal yöntem uygulayabilme");
        return (f, client, esma.Id);
    }

    [Fact]
    public async Task Preview_lists_the_fall_courses_with_instructor_match_and_catalog_state()
    {
        var (f, client, esmaId) = await ArrangeAsync();

        var preview = Ok(await Controller(f, f.HeadBmId, client).Preview(f.BmId, f.ActiveTermId, default));

        Assert.Equal(TermSeason.Fall, preview.Term.Season);
        Assert.Equal(new[] { "3301151", "3301152", "BIL301", "3301351" }, preview.Courses.Select(c => c.Code));

        var math = preview.Courses.Single(c => c.Code == "3301151");
        Assert.Equal(("Sema Servi", (int?)null, 1, 1), (math.InstructorName, math.MatchedUserId, math.Semester, math.ClassYear));
        Assert.False(math.ExistsInCatalog);

        var physics = preview.Courses.Single(c => c.Code == "3301152");
        Assert.Equal(esmaId, physics.MatchedUserId);
        Assert.Equal("Esma Eryılmaz Doğan", physics.MatchedUserFullName);

        var bil301 = preview.Courses.Single(c => c.Code == "BIL301");
        Assert.True(bil301.ExistsInCatalog);
        Assert.True(bil301.AlreadyOffered);
        Assert.Equal(2, bil301.ClassYear);
        Assert.Equal(0, client.DetailCalls);
    }

    [Fact]
    public async Task Setup_opens_courses_assigns_responsibles_and_creates_one_account_per_new_instructor()
    {
        var (f, client, esmaId) = await ArrangeAsync();
        client.FailingDetails.Add("32009");

        var result = Ok(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467", "32009", "50000", "50001", "99999"] }, default));
        var byId = result.Results.ToDictionary(r => r.BolognaCourseId);

        // MATEMATİK-1 → new course, outcome set v1, offering pinned to it, Sema Servi created and assigned.
        var math = byId["38467"];
        Assert.Equal((TermSetupStatus.Created, "Sema Servi", true), (math.Status, math.ResponsibleFullName, math.UserCreated));
        var mathCourse = await f.Db.Courses.Include(c => c.OutcomeSets).ThenInclude(s => s.Outcomes).SingleAsync(c => c.CourseCode == "3301151");
        Assert.Equal((6m, 4, 0, 1, CourseType.Compulsory, "38467"),
            (mathCourse.Ects, mathCourse.TheoryHours, mathCourse.PracticeHours, mathCourse.Semester, mathCourse.CourseType, mathCourse.BolognaCourseId));
        var set = Assert.Single(mathCourse.OutcomeSets);
        Assert.Equal(OutcomeSetSource.Bologna, set.Source);
        Assert.Equal(2, set.Outcomes.Count);
        var mathOffering = await f.Db.CourseOfferings.Include(o => o.Staff).SingleAsync(o => o.Id == math.OfferingId);
        Assert.Equal(set.Id, mathOffering.LearningOutcomeSetId);
        Assert.Equal(f.ActiveTermId, mathOffering.TermId);

        var sema = await f.Db.Users.SingleAsync(u => u.FullName == "Sema Servi");
        Assert.Equal(("sema.servi@selcuk.edu.tr", (int?)f.BmId, true, "Dr. Öğretim Üyesi"), (sema.Email, sema.HomeDepartmentId, sema.MustChangePassword, sema.Title));
        Assert.StartsWith("BLG", sema.PersonnelId);
        Assert.True(sema.PersonnelId.Length <= 20);
        Assert.NotEqual(string.Empty, sema.PasswordHash);
        var responsible = Assert.Single(mathOffering.Staff);
        Assert.Equal((sema.Id, StaffRole.Responsible), (responsible.UserId, responsible.Role));

        // Failed detail: catalog row is still written from the list, but no offering is opened.
        Assert.Equal(TermSetupStatus.Failed, byId["32009"].Status);
        var physics = await f.Db.Courses.SingleAsync(c => c.CourseCode == "3301152");
        Assert.False(await f.Db.CourseOfferings.AnyAsync(o => o.CourseId == physics.Id));

        Assert.Equal(TermSetupStatus.AlreadyOffered, byId["50000"].Status);
        Assert.Equal(f.ActiveOfferingId, byId["50000"].OfferingId);
        Assert.Equal(TermSetupStatus.Failed, byId["99999"].Status);

        // Same coordinator on a second course: matched to the account created above, not a duplicate.
        Assert.Equal((TermSetupStatus.Created, "Sema Servi", false), (byId["50001"].Status, byId["50001"].ResponsibleFullName, byId["50001"].UserCreated));
        Assert.Equal(1, await f.Db.Users.CountAsync(u => u.FullName == "Sema Servi"));

        Assert.Equal(1, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.UserCreated));
        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.OfferingCreated));
        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.StaffAssigned));
        Assert.Equal(3, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.CatalogCourseCreated));

        // Retry once Bologna answers: the existing user is matched by name.
        client.FailingDetails.Clear();
        var retry = Ok(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["32009", "38467"] }, default));
        var retried = retry.Results.Single(r => r.BolognaCourseId == "32009");
        Assert.Equal((TermSetupStatus.Created, "Esma Eryılmaz Doğan", false), (retried.Status, retried.ResponsibleFullName, retried.UserCreated));
        Assert.Contains(await f.Db.OfferingStaff.Where(s => s.OfferingId == retried.OfferingId).ToListAsync(), s => s.UserId == esmaId);
        Assert.Equal(TermSetupStatus.AlreadyOffered, retry.Results.Single(r => r.BolognaCourseId == "38467").Status);
    }

    [Fact]
    public async Task New_account_email_gets_a_numeric_suffix_when_taken()
    {
        var (f, client, _) = await ArrangeAsync();
        f.Db.Users.Add(new User { Email = "sema.servi@selcuk.edu.tr", PersonnelId = "OTHER", FullName = "Başka Kişi", PasswordHash = "x", IsActive = false });
        await f.Db.SaveChangesAsync();

        Ok(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467"] }, default));

        Assert.Equal("sema.servi2@selcuk.edu.tr", (await f.Db.Users.SingleAsync(u => u.FullName == "Sema Servi")).Email);
    }

    [Fact]
    public async Task Guards_scope_term_status_program_and_bologna_failures()
    {
        var (f, client, _) = await ArrangeAsync();
        var request = new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = ["38467"] };

        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Controller(f, f.HeadEemId, client).Setup(f.BmId, request, default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Controller(f, f.ResponsibleId, client).Preview(f.BmId, f.ActiveTermId, default)));

        var closedTermId = await f.Db.AcademicTerms.Where(t => t.Status == TermStatus.Closed).Select(t => t.Id).SingleAsync();
        Assert.Equal((409, "TERM_LOCKED"), Problem(await Controller(f, f.HeadBmId, client).Preview(f.BmId, closedTermId, default)));
        Assert.Equal((409, "TERM_LOCKED"), Problem(await Controller(f, f.HeadBmId, client).Setup(f.BmId,
            new TermSetupRequest { TermId = closedTermId, BolognaCourseIds = ["38467"] }, default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Controller(f, f.DeanId, client).Preview(f.BmId, f.ActiveTermId, default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Controller(f, f.DeanId, client).Setup(f.BmId, request, default)));

        var tooMany = new TermSetupRequest { TermId = f.ActiveTermId, BolognaCourseIds = Enumerable.Range(1, 21).Select(i => i.ToString()).ToList() };
        Assert.Equal(400, Problem(await Controller(f, f.HeadBmId, client).Setup(f.BmId, tooMany, default)).Status);

        Assert.Equal((502, "BOLOGNA_UNAVAILABLE"), Problem(await Controller(f, f.HeadBmId, new FakeBolognaClient { ListUnavailable = true }).Preview(f.BmId, f.ActiveTermId, default)));
        Assert.Equal((502, "BOLOGNA_PARSE_FAILED"), Problem(await Controller(f, f.HeadBmId, new FakeBolognaClient { ListHtml = "<html></html>" }).Preview(f.BmId, f.ActiveTermId, default)));

        (await f.Db.Departments.SingleAsync(d => d.Id == f.BmId)).BolognaProgramId = null;
        await f.Db.SaveChangesAsync();
        Assert.Equal((400, "BOLOGNA_PROGRAM_MISSING"), Problem(await Controller(f, f.HeadBmId, client).Preview(f.BmId, f.ActiveTermId, default)));
        Assert.Equal(0, await f.Db.CourseOfferings.CountAsync(o => o.Course.CourseCode == "3301151"));
    }
}
