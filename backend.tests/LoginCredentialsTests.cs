using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Email;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Bölüm başkanının toplu "Giriş bilgisi gönder" akışı, tek kullanımlık şifre ve zorunlu şifre değişimi.</summary>
public class LoginCredentialsTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    private sealed class FakeEmailSender(bool configured) : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];
        public HashSet<string> FailFor { get; } = [];
        public bool IsConfigured => configured;
        public SmtpStatus Status => new(configured, configured ? "smtp.test" : null, 587, configured ? "sds@test" : null, true, false);
        public string? LoginUrl => "https://sds.test/login";

        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            if (FailFor.Contains(to)) throw new InvalidOperationException("smtp down");
            Sent.Add((to, subject, body));
            return Task.CompletedTask;
        }
    }

    private LoginCredentialsController Controller(OrgFixture f, int actorId, IEmailSender email) => new(
        f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new TemporaryPasswordService(_hasher), email,
        new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId),
        NullLogger<LoginCredentialsController>.Instance);

    private AuthService Auth(OrgFixture f) => new(f.Db, _hasher,
        new JwtTokenService(Options.Create(new JwtOptions { Key = "test-signing-key-test-signing-key-123456" })),
        NullLogger<AuthService>.Instance);

    private static SendLoginCredentialsRequest Request(params int[] ids) => new() { UserIds = [.. ids] };

    private static T Ok<T>(ActionResult<T> result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static int? Status<T>(ActionResult<T> result) => (result.Result as ObjectResult)?.StatusCode;

    [Fact]
    public async Task Email_mode_sends_single_use_48h_passwords_and_keeps_them_out_of_audit()
    {
        var f = await OrgFixture.CreateAsync();
        var mail = new FakeEmailSender(configured: true);
        var before = DateTime.UtcNow;

        var response = Ok(await Controller(f, f.HeadBmId, mail).Send(Request(f.ResponsibleId, f.AssistantId, f.OutsiderId), default));

        Assert.True(response.EmailEnabled);
        Assert.Equal((3, 0, 0), (response.Emailed, response.Listed, response.Skipped));
        Assert.All(response.Results, r => Assert.Null(r.TemporaryPassword));
        Assert.Equal(3, mail.Sent.Count);
        Assert.Contains(mail.Sent, m => m.To == "resp@selcuk.edu.tr" && m.Body.Contains("Tek kullanımlık şifre") && m.Body.Contains("https://sds.test/login"));

        foreach (var id in new[] { f.ResponsibleId, f.AssistantId, f.OutsiderId })
        {
            var user = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
            Assert.True(user.MustChangePassword);
            Assert.True(user.TempPasswordSingleUse);
            Assert.Null(user.TempPasswordUsedAt);
            Assert.InRange(user.TempPasswordExpiresAt!.Value, before.AddHours(47.9), DateTime.UtcNow.AddHours(48.1));
        }

        var rows = await f.Db.AuditLogs.Where(a => a.Action == AuditActions.LoginCredentialsIssued).ToListAsync();
        Assert.Equal(3, rows.Count);
        foreach (var sent in mail.Sent)
        {
            var password = sent.Body.Split('\n').Single(l => l.StartsWith(LoginCredentialsEmail.PasswordLabel)).Trim()[LoginCredentialsEmail.PasswordLabel.Length..];
            Assert.DoesNotContain(rows, r => (r.NewValuesJson ?? "").Contains(password));
        }
    }

    [Fact]
    public async Task List_mode_returns_passwords_once_and_each_works_for_one_sign_in_only()
    {
        var f = await OrgFixture.CreateAsync();
        var mail = new FakeEmailSender(configured: false);

        var response = Ok(await Controller(f, f.HeadBmId, mail).Send(Request(f.ResponsibleId), default));

        Assert.False(response.EmailEnabled);
        Assert.Empty(mail.Sent);
        var row = Assert.Single(response.Results);
        Assert.Equal(LoginCredentialStatus.InList, row.Status);
        Assert.False(string.IsNullOrWhiteSpace(row.TemporaryPassword));

        var first = await Auth(f).LoginAsync(new LoginRequest { Email = "resp@selcuk.edu.tr", Password = row.TemporaryPassword! });
        Assert.True(first.IsSuccess);
        Assert.True(first.Value!.MustChangePassword);
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.OneTimePasswordUsed && a.ActorUserId == f.ResponsibleId).ToListAsync());

        var second = await Auth(f).LoginAsync(new LoginRequest { Email = "resp@selcuk.edu.tr", Password = row.TemporaryPassword! });
        Assert.False(second.IsSuccess);
        Assert.Equal(ErrorCodes.TempPasswordUsed, second.Code);
    }

    [Fact]
    public async Task Expired_single_use_password_is_refused()
    {
        var f = await OrgFixture.CreateAsync();
        var row = Assert.Single(Ok(await Controller(f, f.HeadBmId, new FakeEmailSender(false)).Send(Request(f.OutsiderId), default)).Results);
        (await f.Db.Users.SingleAsync(u => u.Id == f.OutsiderId)).TempPasswordExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await f.Db.SaveChangesAsync();

        var login = await Auth(f).LoginAsync(new LoginRequest { Email = "outsider@selcuk.edu.tr", Password = row.TemporaryPassword! });

        Assert.Equal(ErrorCodes.TempPasswordExpired, login.Code);
    }

    [Fact]
    public async Task Failed_send_and_unverified_address_fall_back_to_the_list()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Users.SingleAsync(u => u.Id == f.AssistantId)).EmailIsPlaceholder = true;
        await f.Db.SaveChangesAsync();
        var mail = new FakeEmailSender(configured: true);
        mail.FailFor.Add("outsider@selcuk.edu.tr");

        var response = Ok(await Controller(f, f.HeadBmId, mail).Send(Request(f.ResponsibleId, f.AssistantId, f.OutsiderId), default));

        Assert.Equal((1, 2), (response.Emailed, response.Listed));
        Assert.Equal(["resp@selcuk.edu.tr"], mail.Sent.Select(m => m.To));
        var placeholder = response.Results.Single(r => r.UserId == f.AssistantId);
        Assert.Equal(LoginCredentialStatus.InList, placeholder.Status);
        Assert.Contains("doğrulanmamış", placeholder.Reason);
        var failed = response.Results.Single(r => r.UserId == f.OutsiderId);
        Assert.Equal(LoginCredentialStatus.InList, failed.Status);
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.LoginCredentialsEmailFailed).ToListAsync());

        // The listed password is the one that works: nobody lost their old password without the head getting the new one.
        var login = await Auth(f).LoginAsync(new LoginRequest { Email = "outsider@selcuk.edu.tr", Password = failed.TemporaryPassword! });
        Assert.True(login.IsSuccess);
    }

    [Fact]
    public async Task Out_of_scope_selection_is_refused_as_a_whole_and_changes_nothing()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Users.SingleAsync(u => u.Id == f.DeanId)).HomeDepartmentId = f.BmId;
        await f.Db.SaveChangesAsync();
        var before = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).PasswordHash;
        var mail = new FakeEmailSender(true);

        Assert.Equal(403, Status(await Controller(f, f.DeanId, mail).Send(Request(f.ResponsibleId), default)));
        Assert.Equal(403, Status(await Controller(f, f.HeadBmId, mail).Send(Request(f.ResponsibleId, f.HeadEemId), default)));
        Assert.Equal(403, Status(await Controller(f, f.HeadBmId, mail).Send(Request(f.ResponsibleId, f.DeanId), default)));
        Assert.Equal(403, Status(await Controller(f, f.ResponsibleId, mail).Send(Request(f.AssistantId), default)));
        Assert.Equal(400, Status(await Controller(f, f.HeadBmId, mail).Send(Request(), default)));
        Assert.Equal(403, Status(await Controller(f, f.DeanId, mail).Delivery(default)));

        Assert.Empty(mail.Sent);
        Assert.Equal(before, (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).PasswordHash);
        Assert.False(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.LoginCredentialsIssued));
    }

    [Fact]
    public async Task Head_cannot_take_over_a_head_candidate_opened_by_the_dekanlik()
    {
        var f = await OrgFixture.CreateAsync();
        var candidate = new User
        {
            Email = "aday@selcuk.edu.tr", PersonnelId = "ADAY1", FullName = "Aday", PasswordHash = "x",
            HomeDepartmentId = f.BmId, IsHeadCandidate = true
        };
        f.Db.Users.Add(candidate);
        await f.Db.SaveChangesAsync();
        f.Db.PasswordResetRequests.Add(new PasswordResetRequest { UserId = candidate.Id });
        await f.Db.SaveChangesAsync();
        var requestId = (await f.Db.PasswordResetRequests.SingleAsync()).Id;

        var users = new UsersController(f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(f.HeadBmId)),
            new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(f.HeadBmId)),
            new FakeCurrentUser(f.HeadBmId), new FakeStaffDirectory());
        var resets = new PasswordResetsController(f.Db,
            new PasswordResetService(f.Db, new TemporaryPasswordService(_hasher), new AuditLogger(f.Db, new FakeCurrentUser(f.HeadBmId)),
                NullLogger<PasswordResetService>.Instance),
            new AccessScopeService(f.Db, new FakeCurrentUser(f.HeadBmId)), new FakeCurrentUser(f.HeadBmId));
        var edit = new SaveUserRequest { PersonnelId = "ADAY1", FullName = "Aday", Email = "ele.gecir@selcuk.edu.tr", HomeDepartmentId = f.BmId };

        Assert.Equal(403, Status(await users.ResetPassword(candidate.Id, default)));
        Assert.Equal(403, Status(await users.Update(candidate.Id, edit, default)));
        Assert.Equal(403, Status(await users.Deactivate(candidate.Id, default)));
        Assert.Equal(403, Status(await Controller(f, f.HeadBmId, new FakeEmailSender(false)).Send(Request(candidate.Id), default)));
        Assert.Equal(403, Status(await resets.Approve(requestId, default)));
        Assert.Equal("x", (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == candidate.Id)).PasswordHash);
    }

    [Fact]
    public void Generated_passwords_never_start_a_csv_formula()
    {
        var service = new TemporaryPasswordService(_hasher);
        for (var i = 0; i < 2000; i++)
        {
            var password = service.Generate();
            Assert.DoesNotContain(password, c => c is '@' or '=' or '+' or '-');
        }
    }

    [Fact]
    public async Task Own_account_and_inactive_users_are_skipped()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Users.SingleAsync(u => u.Id == f.OutsiderId)).IsActive = false;
        await f.Db.SaveChangesAsync();

        var response = Ok(await Controller(f, f.HeadBmId, new FakeEmailSender(false)).Send(Request(f.HeadBmId, f.OutsiderId, f.ResponsibleId), default));

        Assert.Equal((1, 2), (response.Listed, response.Skipped));
        Assert.False((await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.HeadBmId)).MustChangePassword);
        Assert.True(Ok(await Controller(f, f.HeadBmId, new FakeEmailSender(true)).Delivery(default)).EmailEnabled);
    }

    [Fact]
    public async Task Forced_change_needs_no_current_password_and_the_normal_change_still_does()
    {
        var f = await OrgFixture.CreateAsync();
        var row = Assert.Single(Ok(await Controller(f, f.HeadBmId, new FakeEmailSender(false)).Send(Request(f.ResponsibleId), default)).Results);
        var auth = Auth(f);
        await auth.LoginAsync(new LoginRequest { Email = "resp@selcuk.edu.tr", Password = row.TemporaryPassword! });

        var same = await auth.SetInitialPasswordAsync(f.ResponsibleId,
            new SetInitialPasswordRequest { NewPassword = row.TemporaryPassword!, ConfirmNewPassword = row.TemporaryPassword! });
        Assert.Equal(ServiceErrorType.Validation, same.ErrorType);

        var set = await auth.SetInitialPasswordAsync(f.ResponsibleId,
            new SetInitialPasswordRequest { NewPassword = "YeniSifre2026", ConfirmNewPassword = "YeniSifre2026" });
        Assert.True(set.IsSuccess);
        Assert.False(set.Value!.MustChangePassword);
        var user = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId);
        Assert.Equal((false, false, (DateTime?)null, (DateTime?)null),
            (user.MustChangePassword, user.TempPasswordSingleUse, user.TempPasswordUsedAt, user.TempPasswordExpiresAt));
        Assert.Single(await f.Db.AuditLogs.Where(a => a.Action == AuditActions.InitialPasswordSet).ToListAsync());

        // Once the change is no longer forced, the shortcut is closed...
        var again = await auth.SetInitialPasswordAsync(f.ResponsibleId,
            new SetInitialPasswordRequest { NewPassword = "BaskaSifre2026", ConfirmNewPassword = "BaskaSifre2026" });
        Assert.Equal(ServiceErrorType.Conflict, again.ErrorType);

        // ...and the normal change keeps asking for the current password.
        var wrong = await auth.ChangePasswordAsync(f.ResponsibleId,
            new ChangePasswordRequest { CurrentPassword = "yanlis", NewPassword = "BaskaSifre2026", ConfirmNewPassword = "BaskaSifre2026" });
        Assert.False(wrong.IsSuccess);
        Assert.True((await auth.LoginAsync(new LoginRequest { Email = "resp@selcuk.edu.tr", Password = "YeniSifre2026" })).IsSuccess);
    }

    [Fact]
    public async Task One_time_sign_in_keeps_the_session_valid_but_locked_to_the_password_change()
    {
        var f = await OrgFixture.CreateAsync();
        var row = Assert.Single(Ok(await Controller(f, f.HeadBmId, new FakeEmailSender(false)).Send(Request(f.ResponsibleId), default)).Results);
        var stampAtIssue = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).SecurityStamp;

        Assert.True((await Auth(f).LoginAsync(new LoginRequest { Email = "resp@selcuk.edu.tr", Password = row.TemporaryPassword! })).IsSuccess);
        var stamp = (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).SecurityStamp;
        Assert.Equal(stampAtIssue, stamp); // marking the password used must not invalidate the token just issued

        var filter = new PasswordChangeRequiredFilter(f.Db);
        var blocked = await RunFilterAsync(filter, f.ResponsibleId, stamp, allowedWhileForced: false);
        Assert.Equal(403, (blocked as ObjectResult)?.StatusCode);
        Assert.Null(await RunFilterAsync(filter, f.ResponsibleId, stamp, allowedWhileForced: true));
    }

    private static async Task<IActionResult?> RunFilterAsync(PasswordChangeRequiredFilter filter, int userId, string stamp, bool allowedWhileForced)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AppClaimTypes.UserId, userId.ToString()), new Claim(AppClaimTypes.SecurityStamp, stamp)], "test"))
        };
        var descriptor = new ControllerActionDescriptor
        {
            EndpointMetadata = allowedWhileForced ? [new AllowWhilePasswordChangeRequiredAttribute()] : []
        };
        var context = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), descriptor), []);
        await filter.OnAuthorizationAsync(context);
        return context.Result;
    }
}

public class LoginCredentialsEmailTests
{
    [Fact]
    public void Template_carries_name_credentials_expiry_and_steps()
    {
        var body = LoginCredentialsEmail.Body("Dr. Öğr. Üyesi Ayşe Yılmaz", "ayse@selcuk.edu.tr", "Xy7-pQ2m",
            new DateTime(2026, 12, 16, 14, 30, 0), "https://sds.test/login");

        Assert.StartsWith("Sayın Dr. Öğr. Üyesi Ayşe Yılmaz,", body);
        Assert.Contains("Kullanıcı adı (e-posta): ayse@selcuk.edu.tr", body);
        Assert.Contains($"{LoginCredentialsEmail.PasswordLabel}Xy7-pQ2m", body);
        Assert.Contains("Son geçerlilik: 16.12.2026 14:30 (Türkiye saati)", body);
        Assert.Contains("Giriş sayfası: https://sds.test/login", body);
        Assert.Contains("1. Yukarıdaki giriş sayfasını açın.", body);
        Assert.Contains("lütfen yanıtlamayın", body);
    }

    [Fact]
    public void Without_a_login_address_the_line_is_left_out()
    {
        var body = LoginCredentialsEmail.Body("Ali Veli", "ali@selcuk.edu.tr", "pw", new DateTime(2026, 12, 16), null);
        Assert.DoesNotContain("Giriş sayfası:", body);
        Assert.Contains("1. Sınav Değerlendirme Sistemi'nin giriş sayfasını açın.", body);
    }
}
