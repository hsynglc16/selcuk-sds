using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class DirectoryEmailSyncTests
{
    private static UsersController Controller(OrgFixture f, int actorId, IStaffDirectory directory)
    {
        var user = new FakeCurrentUser(actorId);
        return new UsersController(f.Db, new AccessScopeService(f.Db, user), new TemporaryPasswordService(new BCryptPasswordHasher(4)),
            new AuditLogger(f.Db, user), user, directory);
    }

    [Fact]
    public async Task Replaces_placeholder_emails_of_bologna_accounts_only()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.Users.AddRange(
            new User { Email = "ayse.ornek@selcuk.edu.tr", PersonnelId = "BLG10000001", FullName = "Ayşe Örnek", PasswordHash = "x", HomeDepartmentId = f.BmId, EmailIsPlaceholder = true },
            new User { Email = "veli.yok@selcuk.edu.tr", PersonnelId = "BLG10000002", FullName = "Veli Yok", PasswordHash = "x", HomeDepartmentId = f.BmId, EmailIsPlaceholder = true },
            new User { Email = "manual@selcuk.edu.tr", PersonnelId = "90001", FullName = "Elle Açılan", PasswordHash = "x", HomeDepartmentId = f.BmId });
        await f.Db.SaveChangesAsync();
        var directory = new FakeStaffDirectory(
            new StaffDirectoryEntry("Doç. Dr.", "Ayşe Örnek", "aornek@selcuk.edu.tr", "https://selcuk.edu.tr/icerik/personelbilgi/aornek", null, "Teknoloji Fakültesi"),
            new StaffDirectoryEntry("Dr.", "Elle Açılan", "baska@selcuk.edu.tr", null, null, "Teknoloji Fakültesi"));

        var result = await Controller(f, f.HeadBmId, directory).SyncDirectoryEmails(f.BmId, default);

        var dto = Assert.IsType<SyncDirectoryEmailsResultDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal((1, 0), (dto.Updated, dto.AlreadyCorrect));
        Assert.Equal(["Veli Yok"], dto.NotFound);
        Assert.Equal("aornek@selcuk.edu.tr", (await f.Db.Users.SingleAsync(u => u.FullName == "Ayşe Örnek")).Email);
        Assert.Equal("manual@selcuk.edu.tr", (await f.Db.Users.SingleAsync(u => u.FullName == "Elle Açılan")).Email);
        // A confirmed address loses the "unverified" mark; one still missing from the directory keeps it.
        Assert.False((await f.Db.Users.SingleAsync(u => u.FullName == "Ayşe Örnek")).EmailIsPlaceholder);
        Assert.True((await f.Db.Users.SingleAsync(u => u.FullName == "Veli Yok")).EmailIsPlaceholder);
    }

    [Fact]
    public async Task Head_of_another_department_is_refused()
    {
        var f = await OrgFixture.CreateAsync();

        var result = await Controller(f, f.HeadEemId, new FakeStaffDirectory()).SyncDirectoryEmails(f.BmId, default);

        Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }
}
