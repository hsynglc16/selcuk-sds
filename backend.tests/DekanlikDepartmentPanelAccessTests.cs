using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>
/// Dekanlık Bölüm Paneli'ne hiçbir şekilde erişemez (403); Bölüm Başkanı'nın erişimi aynen kalır.
/// Dekanlık'ın eski Bölüm Paneli işleri (başkan hesapları, başkanların şifre talepleri) Dekanlık Paneli uç noktalarına taşındı.
/// </summary>
public class DekanlikDepartmentPanelAccessTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    private UsersController Users(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId), new FakeStaffDirectory());

    private PasswordResetService ResetService(OrgFixture f, int actorId) => new(
        f.Db, new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(actorId)),
        NullLogger<PasswordResetService>.Instance);

    private PasswordResetsController Resets(OrgFixture f, int actorId) => new(
        f.Db, ResetService(f, actorId), new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private FacultyAccountsController Faculty(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        ResetService(f, actorId), new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private static CatalogCoursesController Catalog(OrgFixture f, int actorId)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(f.Db, user);
        return new CatalogCoursesController(f.Db, new AccessScopeService(f.Db, user), audit, new OutcomeSetService(f.Db, audit, user));
    }

    private static int? Status<T>(ActionResult<T> result) => result.Result switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        null => 200,
        _ => null
    };

    private static SaveUserRequest NewUser(int departmentId, string key = "yeni") => new()
    {
        PersonnelId = $"P{key}", FullName = $"Yeni {key}", Email = $"{key}@selcuk.edu.tr", HomeDepartmentId = departmentId
    };

    private static async Task<int> AddResetRequestAsync(OrgFixture f, int userId)
    {
        var request = new PasswordResetRequest { UserId = userId };
        f.Db.PasswordResetRequests.Add(request);
        await f.Db.SaveChangesAsync();
        return request.Id;
    }

    // ==================== BÖLÜM KADROSU ====================

    [Fact]
    public async Task Dekanlik_gets_403_on_every_department_staff_endpoint()
    {
        var f = await OrgFixture.CreateAsync();
        var users = Users(f, f.DeanId);

        Assert.Equal(403, Status(await users.List(default)));
        Assert.Equal(403, Status(await users.Get(f.OutsiderId, default)));
        Assert.Equal(403, Status(await users.Create(NewUser(f.BmId), default)));
        Assert.Equal(403, Status(await users.Update(f.OutsiderId, NewUser(f.BmId), default)));
        Assert.Equal(403, Status(await users.Deactivate(f.OutsiderId, default)));
        Assert.Equal(403, Status(await users.Activate(f.OutsiderId, default)));
        Assert.Equal(403, Status(await users.ResetPassword(f.OutsiderId, default)));
        Assert.Equal(403, Status(await users.SyncDirectoryEmails(f.BmId, default)));
        Assert.False(await f.Db.Users.AnyAsync(u => u.Email == "yeni@selcuk.edu.tr"));
    }

    [Fact]
    public async Task Department_head_keeps_access_to_department_staff_endpoints()
    {
        var f = await OrgFixture.CreateAsync();
        var users = Users(f, f.HeadBmId);

        Assert.Equal(200, Status(await users.List(default)));
        Assert.Equal(200, Status(await users.Get(f.OutsiderId, default)));
        Assert.Equal(201, Status(await users.Create(NewUser(f.BmId), default)));
        Assert.Equal(200, Status(await users.ResetPassword(f.OutsiderId, default)));
        Assert.Equal(200, Status(await users.Deactivate(f.OutsiderId, default)));
        Assert.Equal(200, Status(await users.Activate(f.OutsiderId, default)));
        Assert.Equal(200, Status(await users.SyncDirectoryEmails(f.BmId, default)));
    }

    [Fact]
    public async Task Dekanlik_who_is_also_a_head_keeps_head_access_only_for_own_department()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.UserRoleAssignments.Add(new UserRoleAssignment
        {
            UserId = f.DeanId, Role = OrgRole.DepartmentHead, DepartmentId = f.EemId, AssignedById = f.DeanId
        });
        (await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.HeadEemId)).RevokedAt = DateTime.UtcNow;
        await f.Db.SaveChangesAsync();

        Assert.Equal(201, Status(await Users(f, f.DeanId).Create(NewUser(f.EemId), default)));
        Assert.Equal(403, Status(await Users(f, f.DeanId).Create(NewUser(f.BmId, "bm"), default)));
    }

    // ==================== ŞİFRE TALEPLERİ (BÖLÜM) ====================

    [Fact]
    public async Task Dekanlik_gets_403_on_department_password_reset_endpoints_and_head_processes_staff_requests()
    {
        var f = await OrgFixture.CreateAsync();
        var requestId = await AddResetRequestAsync(f, f.ResponsibleId);

        Assert.Equal(403, Status(await Resets(f, f.DeanId).List(PasswordResetStatus.Pending, default)));
        Assert.Equal(403, Status(await Resets(f, f.DeanId).Approve(requestId, default)));
        Assert.Equal(403, Status(await Resets(f, f.DeanId).Reject(requestId, default)));

        var listed = Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(
            Assert.IsType<OkObjectResult>((await Resets(f, f.HeadBmId).List(PasswordResetStatus.Pending, default)).Result).Value);
        Assert.Equal(requestId, Assert.Single(listed).Id);
        Assert.Equal(200, Status(await Resets(f, f.HeadBmId).Approve(requestId, default)));
    }

    // ==================== DERS KATALOĞU ====================

    [Fact]
    public async Task Dekanlik_gets_403_on_catalog_writes_and_head_keeps_them()
    {
        var f = await OrgFixture.CreateAsync();
        var courseId = (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).Id;
        SaveCatalogCourseRequest Course(string code) => new() { DepartmentId = f.BmId, CourseCode = code, CourseName = "Algoritmalar" };
        var outcomes = new CreateOutcomeSetRequest { Note = "elle", Outcomes = [new OutcomeInput { Description = "Çıktı" }] };

        Assert.Equal(403, Status(await Catalog(f, f.DeanId).List(null, null, default)));
        Assert.Equal(403, Status(await Catalog(f, f.DeanId).List(f.BmId, null, default)));
        Assert.Equal(403, Status(await Catalog(f, f.HeadBmId).List(f.EemId, null, default)));
        var own = Assert.IsAssignableFrom<IReadOnlyList<CatalogCourseDto>>(
            Assert.IsType<OkObjectResult>((await Catalog(f, f.HeadBmId).List(null, null, default)).Result).Value);
        Assert.Equal(["BIL301"], own.Select(c => c.CourseCode));

        Assert.Equal(403, Status(await Catalog(f, f.DeanId).Create(Course("BIL999"), default)));
        Assert.Equal(403, Status(await Catalog(f, f.DeanId).Update(courseId, Course("BIL301"), default)));
        Assert.Equal(403, Status(await Catalog(f, f.DeanId).CreateOutcomeSet(courseId, outcomes, default)));

        Assert.Equal(200, Status(await Catalog(f, f.HeadBmId).Create(Course("BIL999"), default)));
        Assert.Equal(200, Status(await Catalog(f, f.HeadBmId).Update(courseId, Course("BIL301"), default)));
        Assert.Equal(200, Status(await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, outcomes, default)));
    }

    // ==================== DERS AÇILIŞI ====================

    [Fact]
    public async Task Dekanlik_gets_403_on_opening_a_course_and_head_keeps_it()
    {
        var f = await OrgFixture.CreateAsync();
        var course = new Course { DepartmentId = f.BmId, CourseCode = "BIL401", CourseName = "Yapay Zeka" };
        f.Db.Courses.Add(course);
        await f.Db.SaveChangesAsync();
        var request = new CreateOfferingRequest { CourseId = course.Id, TermId = f.ActiveTermId };

        Assert.Equal(403, Status(await UsersAndOfferingsControllersTests.CreateOfferingsController(f, f.DeanId).Create(request, default)));
        Assert.Equal(200, Status(await UsersAndOfferingsControllersTests.CreateOfferingsController(f, f.HeadBmId).Create(request, default)));
    }

    [Theory]
    [InlineData(nameof(OfferingsController.Delete))]
    [InlineData(nameof(OfferingsController.AddResponsible))]
    [InlineData(nameof(OfferingsController.RemoveResponsible))]
    [InlineData(nameof(OfferingsController.AddAssistant))]
    [InlineData(nameof(OfferingsController.RemoveAssistant))]
    public async Task Dekanlik_gets_403_on_offering_staffing_endpoints_and_head_passes(string actionName)
    {
        var f = await OrgFixture.CreateAsync();
        var action = FilterHarness.ScopedActions()
            .Single(m => m.DeclaringType!.Name == nameof(OfferingsController) && m.Name == actionName);

        var dean = await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.DeanId)), action, f.ActiveOfferingId);
        Assert.Equal(403, FilterHarness.StatusOf(dean));
        Assert.Equal("FORBIDDEN_SCOPE", FilterHarness.CodeOf(dean));

        Assert.Null(await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.HeadBmId)), action, f.ActiveOfferingId));
    }

    [Fact]
    public async Task Dekanlik_still_views_offerings_outside_the_department_panel()
    {
        var f = await OrgFixture.CreateAsync();
        var action = FilterHarness.ScopedActions()
            .Single(m => m.DeclaringType!.Name == nameof(OfferingsController) && m.Name == nameof(OfferingsController.Get));

        Assert.Null(await FilterHarness.RunAsync(new AccessScopeService(f.Db, new FakeCurrentUser(f.DeanId)), action, f.ActiveOfferingId));
    }

    // ==================== DEKANLIK PANELİ: BAŞKAN HESAPLARI ====================

    [Fact]
    public async Task Dekanlik_opens_a_head_candidate_account_and_assigns_the_head_role_in_one_step()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.UserRoleAssignments.SingleAsync(a => a.UserId == f.HeadEemId)).RevokedAt = DateTime.UtcNow;
        await f.Db.SaveChangesAsync();

        var request = new CreateHeadAccountRequest
        {
            PersonnelId = "B1", FullName = "Aday Başkan", Email = "Aday@Selcuk.edu.tr", HomeDepartmentId = f.EemId, HeadOfDepartmentId = f.EemId
        };
        var created = Assert.IsType<CreateUserResponse>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).CreateHeadAccount(request, default)).Result).Value);

        Assert.Equal("aday@selcuk.edu.tr", created.User.Email);
        Assert.True(created.User.MustChangePassword);
        Assert.Equal([f.EemId], created.User.HeadOfDepartmentIds);
        Assert.False(string.IsNullOrWhiteSpace(created.TemporaryPassword));
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.OrgRoleAssigned).ToListAsync());

        var heads = Assert.IsAssignableFrom<IReadOnlyList<UserDto>>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).Accounts(default)).Result).Value);
        // Kurumsal Hesaplar: the new head, the other active head and the Dekanlık account (former head EEM is out).
        Assert.Equal(new[] { created.User.Id, f.HeadBmId, f.DeanId }.Order(), heads.Select(h => h.Id).Order());
        Assert.True(heads.Single(h => h.Id == created.User.Id).IsHeadCandidate);
    }

    [Fact]
    public async Task Head_candidate_account_without_role_and_department_with_active_head_are_handled()
    {
        var f = await OrgFixture.CreateAsync();

        // Department already has an active head: nothing is created.
        var clash = new CreateHeadAccountRequest
        {
            PersonnelId = "B2", FullName = "Aday", Email = "aday2@selcuk.edu.tr", HomeDepartmentId = f.BmId, HeadOfDepartmentId = f.BmId
        };
        Assert.Equal(409, Status(await Faculty(f, f.DeanId).CreateHeadAccount(clash, default)));
        Assert.False(await f.Db.Users.AnyAsync(u => u.Email == "aday2@selcuk.edu.tr"));

        // Without a department the candidate gets an account only; the role is given later from Kurumsal Roller.
        clash.HeadOfDepartmentId = null;
        var created = Assert.IsType<CreateUserResponse>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).CreateHeadAccount(clash, default)).Result).Value);
        Assert.Empty(created.User.HeadOfDepartmentIds);
        Assert.True(created.User.IsHeadCandidate);

        // The candidate stays on the Dekanlık list and gets a temporary password from there.
        var listed = Assert.IsAssignableFrom<IReadOnlyList<UserDto>>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).Accounts(default)).Result).Value);
        Assert.Contains(listed, u => u.Id == created.User.Id);
        Assert.Equal(200, Status(await Faculty(f, f.DeanId).ResetAccountPassword(created.User.Id, default)));

        // Its forgot-password request goes to the Dekanlık, not to the department queue.
        var requestId = await AddResetRequestAsync(f, created.User.Id);
        var headQueue = Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(
            Assert.IsType<OkObjectResult>((await Resets(f, f.HeadBmId).List(PasswordResetStatus.Pending, default)).Result).Value);
        Assert.DoesNotContain(headQueue, r => r.Id == requestId);
        Assert.Equal(200, Status(await Faculty(f, f.DeanId).ApprovePasswordReset(requestId, default)));
    }

    [Fact]
    public async Task Dekanlik_edits_and_deactivates_dekanlik_and_department_less_accounts_but_not_system_admins()
    {
        var f = await OrgFixture.CreateAsync();
        var secondDean = new User { Email = "dean2@selcuk.edu.tr", PersonnelId = "DEAN2", FullName = "İkinci Dekanlık", PasswordHash = "x" };
        var noDepartment = new User { Email = "bolumsuz@selcuk.edu.tr", PersonnelId = "NODEPT", FullName = "Bölümsüz", PasswordHash = "x" };
        var sysAdmin = new User { Email = "bidb@selcuk.edu.tr", PersonnelId = "BIDB", FullName = "Bilgi İşlem", PasswordHash = "x", IsSystemAdmin = true };
        f.Db.Users.AddRange(secondDean, noDepartment, sysAdmin);
        await f.Db.SaveChangesAsync();
        f.Db.UserRoleAssignments.Add(new UserRoleAssignment
        {
            UserId = secondDean.Id, Role = OrgRole.FacultyManagement, FacultyId = f.FacultyId, AssignedById = f.DeanId
        });
        await f.Db.SaveChangesAsync();
        var faculty = Faculty(f, f.DeanId);

        var listed = Assert.IsAssignableFrom<IReadOnlyList<UserDto>>(
            Assert.IsType<OkObjectResult>((await faculty.Accounts(default)).Result).Value).Select(u => u.Id).ToList();
        Assert.Contains(secondDean.Id, listed);
        Assert.Contains(noDepartment.Id, listed);
        Assert.DoesNotContain(sysAdmin.Id, listed);
        Assert.DoesNotContain(f.OutsiderId, listed);

        var edit = new UpdateFacultyAccountRequest { PersonnelId = "DEAN2", FullName = "İkinci Dekanlık", Title = "Prof. Dr.", Email = "dean2@selcuk.edu.tr", HomeDepartmentId = f.EemId };
        Assert.Equal(200, Status(await faculty.UpdateAccount(secondDean.Id, edit, default)));
        Assert.Equal(200, Status(await faculty.DeactivateAccount(secondDean.Id, default)));
        Assert.Equal(200, Status(await faculty.DeactivateAccount(noDepartment.Id, default)));

        // A Dekanlık account without a home department is edited without being given one.
        var self = new UpdateFacultyAccountRequest { PersonnelId = "DEAN", FullName = "Dekan", Email = "dean@selcuk.edu.tr", HomeDepartmentId = null };
        Assert.Equal(200, Status(await faculty.UpdateAccount(f.DeanId, self, default)));
        var stored = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.DeanId);
        Assert.Equal(("Dekan", (int?)null), (stored.FullName, stored.HomeDepartmentId));

        Assert.Equal(404, Status(await faculty.ResetAccountPassword(sysAdmin.Id, default)));
        Assert.Equal(404, Status(await faculty.DeactivateAccount(sysAdmin.Id, default)));

        // The last active Dekanlık and the caller's own account stay active.
        Assert.Equal(409, Status(await faculty.DeactivateAccount(f.DeanId, default)));
    }

    [Fact]
    public async Task Dekanlik_manages_head_accounts_but_not_other_staff_through_the_faculty_endpoints()
    {
        var f = await OrgFixture.CreateAsync();
        var faculty = Faculty(f, f.DeanId);
        var edit = new UpdateFacultyAccountRequest
        {
            PersonnelId = "HEADBM", FullName = "Bölüm Başkanı BM", Title = "Prof. Dr.", Email = "headbm@selcuk.edu.tr", HomeDepartmentId = f.BmId
        };

        Assert.Equal(200, Status(await faculty.UpdateAccount(f.HeadBmId, edit, default)));
        Assert.Equal("Prof. Dr.", (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.HeadBmId)).Title);
        Assert.Equal(200, Status(await faculty.ResetAccountPassword(f.HeadBmId, default)));
        Assert.Equal(200, Status(await faculty.DeactivateAccount(f.HeadBmId, default)));
        Assert.Equal(200, Status(await faculty.ActivateAccount(f.HeadBmId, default)));

        // A plain instructor is not a head account: the department head manages them.
        Assert.Equal(404, Status(await faculty.ResetAccountPassword(f.OutsiderId, default)));
        Assert.Equal(404, Status(await faculty.DeactivateAccount(f.OutsiderId, default)));
    }

    [Fact]
    public async Task Department_head_and_instructor_get_403_on_faculty_account_endpoints()
    {
        var f = await OrgFixture.CreateAsync();
        var requestId = await AddResetRequestAsync(f, f.HeadEemId);

        foreach (var actor in new[] { f.HeadBmId, f.ResponsibleId })
        {
            var faculty = Faculty(f, actor);
            Assert.Equal(403, Status(await faculty.Accounts(default)));
            Assert.Equal(403, Status(await faculty.CreateHeadAccount(new CreateHeadAccountRequest
            {
                PersonnelId = "X1", FullName = "X", Email = "x@selcuk.edu.tr", HomeDepartmentId = f.BmId
            }, default)));
            Assert.Equal(403, Status(await faculty.ResetAccountPassword(f.HeadEemId, default)));
            Assert.Equal(403, Status(await faculty.PasswordResets(PasswordResetStatus.Pending, default)));
            Assert.Equal(403, Status(await faculty.ApprovePasswordReset(requestId, default)));
            Assert.Equal(403, Status(await faculty.RejectPasswordReset(requestId, default)));
        }
    }

    // ==================== DEKANLIK PANELİ: ŞİFRE TALEPLERİ ====================

    [Fact]
    public async Task Head_password_reset_goes_to_dekanlik_not_to_the_department_queue()
    {
        var f = await OrgFixture.CreateAsync();
        var headRequest = await AddResetRequestAsync(f, f.HeadBmId);
        var staffRequest = await AddResetRequestAsync(f, f.ResponsibleId);

        var deanQueue = Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).PasswordResets(PasswordResetStatus.Pending, default)).Result).Value);
        Assert.Equal(headRequest, Assert.Single(deanQueue).Id);

        var headQueue = Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(
            Assert.IsType<OkObjectResult>((await Resets(f, f.HeadBmId).List(PasswordResetStatus.Pending, default)).Result).Value);
        Assert.Equal(staffRequest, Assert.Single(headQueue).Id);

        // Each queue processes only its own requests.
        Assert.Equal(403, Status(await Resets(f, f.HeadBmId).Approve(headRequest, default)));
        Assert.Equal(403, Status(await Faculty(f, f.DeanId).ApprovePasswordReset(staffRequest, default)));

        var approval = Assert.IsType<PasswordResetApprovalResponse>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).ApprovePasswordReset(headRequest, default)).Result).Value);
        Assert.False(string.IsNullOrWhiteSpace(approval.TemporaryPassword));
        Assert.Equal(f.DeanId, approval.Request.ProcessedByUserId);
    }

    [Fact]
    public async Task Dekanlik_rejects_a_head_password_reset_request()
    {
        var f = await OrgFixture.CreateAsync();
        var headRequest = await AddResetRequestAsync(f, f.HeadEemId);

        var rejected = Assert.IsType<PasswordResetRequestDto>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).RejectPasswordReset(headRequest, default)).Result).Value);
        Assert.Equal(PasswordResetStatus.Rejected, rejected.Status);
        Assert.Equal(404, Status(await Faculty(f, f.DeanId).ApprovePasswordReset(headRequest + 100, default)));
    }

    [Fact]
    public async Task Request_of_an_account_without_home_department_goes_to_dekanlik()
    {
        var f = await OrgFixture.CreateAsync();
        var admin = new User
        {
            Email = "bidb@selcuk.edu.tr", PersonnelId = "BIDB", FullName = "Bilgi İşlem", PasswordHash = "x",
            IsSystemAdmin = true, HomeDepartmentId = null
        };
        f.Db.Users.Add(admin);
        await f.Db.SaveChangesAsync();
        var requestId = await AddResetRequestAsync(f, admin.Id);

        var deanQueue = Assert.IsAssignableFrom<IReadOnlyList<PasswordResetRequestDto>>(
            Assert.IsType<OkObjectResult>((await Faculty(f, f.DeanId).PasswordResets(PasswordResetStatus.Pending, default)).Result).Value);
        Assert.Equal(requestId, Assert.Single(deanQueue).Id);
        Assert.Equal(200, Status(await Faculty(f, f.DeanId).ApprovePasswordReset(requestId, default)));
    }

    // ==================== YETKİ YÜKSELTME ====================

    [Fact]
    public async Task Head_cannot_take_over_a_dekanlik_account_in_own_department()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Users.SingleAsync(u => u.Id == f.DeanId)).HomeDepartmentId = f.BmId;
        await f.Db.SaveChangesAsync();
        var users = Users(f, f.HeadBmId);
        var edit = new SaveUserRequest { PersonnelId = "DEAN", FullName = "dean", Email = "ele.gecir@selcuk.edu.tr", HomeDepartmentId = f.BmId };

        Assert.Equal(403, Status(await users.ResetPassword(f.DeanId, default)));
        Assert.Equal(403, Status(await users.Update(f.DeanId, edit, default)));
        Assert.Equal(403, Status(await users.Deactivate(f.DeanId, default)));
        Assert.Equal("dean@selcuk.edu.tr", (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.DeanId)).Email);

        // The head still manages plain staff and their own account.
        Assert.Equal(200, Status(await users.ResetPassword(f.OutsiderId, default)));
        Assert.Equal(200, Status(await users.ResetPassword(f.HeadBmId, default)));
    }
}
