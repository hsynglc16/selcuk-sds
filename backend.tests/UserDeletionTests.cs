using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Kullanıcı silme: Bölüm Paneli, Dekanlık Paneli (Kurumsal Hesaplar); Sistem Admini testleri SystemAdminTests'te.</summary>
public class UserDeletionTests
{
    private readonly BCryptPasswordHasher _hasher = new(4);

    private UsersController Users(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId), new FakeStaffDirectory());

    private FacultyAccountsController Faculty(OrgFixture f, int actorId) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher),
        new PasswordResetService(f.Db, new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(actorId)),
            NullLogger<PasswordResetService>.Instance),
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private static int? Status(IActionResult result) => result is NoContentResult ? 204 : (result as ObjectResult)?.StatusCode;

    private static async Task<User> AddUserAsync(OrgFixture f, string key, int? departmentId, bool headCandidate = false)
    {
        var user = new User
        {
            Email = $"{key}@selcuk.edu.tr", PersonnelId = key.ToUpperInvariant(), FullName = key, PasswordHash = "x",
            HomeDepartmentId = departmentId, IsHeadCandidate = headCandidate
        };
        f.Db.Users.Add(user);
        await f.Db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Head_deletes_a_department_user_without_history()
    {
        var f = await OrgFixture.CreateAsync();
        var user = await AddUserAsync(f, "yeni", f.BmId);
        f.Db.PasswordResetRequests.Add(new PasswordResetRequest { UserId = user.Id });
        await f.Db.SaveChangesAsync();

        Assert.Equal(204, Status(await Users(f, f.HeadBmId).Delete(user.Id, default)));

        Assert.False(await f.Db.Users.AnyAsync(u => u.Id == user.Id));
        Assert.False(await f.Db.PasswordResetRequests.AnyAsync(r => r.UserId == user.Id));
        var log = await f.Db.AuditLogs.SingleAsync(a => a.Action == AuditActions.UserDeleted);
        Assert.Contains("yeni@selcuk.edu.tr", log.OldValuesJson);
    }

    [Fact]
    public async Task User_with_course_assignments_is_not_deleted()
    {
        var f = await OrgFixture.CreateAsync();

        var result = await Users(f, f.HeadBmId).Delete(f.ResponsibleId, default);

        Assert.Equal(StatusCodes.Status409Conflict, Status(result));
        Assert.Contains("görevlendirme", Assert.IsType<ProblemDetails>(((ObjectResult)result).Value).Detail);
        Assert.True(await f.Db.Users.AnyAsync(u => u.Id == f.ResponsibleId));
    }

    [Fact]
    public async Task Head_cannot_delete_other_departments_institutional_accounts_or_self()
    {
        var f = await OrgFixture.CreateAsync();
        var eemUser = await AddUserAsync(f, "eemli", f.EemId);
        var heads = Users(f, f.HeadBmId);

        Assert.Equal(StatusCodes.Status403Forbidden, Status(await heads.Delete(eemUser.Id, default)));
        Assert.Equal(StatusCodes.Status403Forbidden, Status(await heads.Delete(f.HeadEemId, default)));
        Assert.Equal(StatusCodes.Status409Conflict, Status(await heads.Delete(f.HeadBmId, default)));
        Assert.True(await f.Db.Users.AnyAsync(u => u.Id == eemUser.Id));
    }

    [Fact]
    public async Task Dekanlik_deletes_a_head_candidate_but_not_itself_or_department_staff()
    {
        var f = await OrgFixture.CreateAsync();
        var candidate = await AddUserAsync(f, "aday", f.BmId, headCandidate: true);
        var faculty = Faculty(f, f.DeanId);

        Assert.Equal(204, Status(await faculty.DeleteAccount(candidate.Id, default)));
        Assert.False(await f.Db.Users.AnyAsync(u => u.Id == candidate.Id));

        Assert.Equal(StatusCodes.Status409Conflict, Status(await faculty.DeleteAccount(f.DeanId, default)));
        Assert.Equal(StatusCodes.Status404NotFound, Status(await faculty.DeleteAccount(f.OutsiderId, default)));
        Assert.True(await f.Db.Users.AnyAsync(u => u.Id == f.OutsiderId));
    }

    [Fact]
    public async Task Department_head_role_goes_with_the_deleted_account()
    {
        var f = await OrgFixture.CreateAsync();
        var head = await AddUserAsync(f, "yenibaskan", f.BmId, headCandidate: true);
        var dept = new Department { FacultyId = f.FacultyId, Code = "YZM", Name = "Yazılım" };
        f.Db.Departments.Add(dept);
        await f.Db.SaveChangesAsync();
        f.Db.UserRoleAssignments.Add(new UserRoleAssignment { UserId = head.Id, Role = OrgRole.DepartmentHead, DepartmentId = dept.Id, AssignedById = f.DeanId });
        await f.Db.SaveChangesAsync();

        Assert.Equal(204, Status(await Faculty(f, f.DeanId).DeleteAccount(head.Id, default)));

        Assert.False(await f.Db.UserRoleAssignments.AnyAsync(a => a.UserId == head.Id));
    }
}
