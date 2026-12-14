using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Api.Services.SystemAdmin;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Madde 12: Bilgi İşlem Yöneticisi (Sistem Admini) — yönetici hesapları, şifre sıfırlama, şifreli yapay zekâ anahtarı.</summary>
public class SystemAdminTests : IDisposable
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);
    private readonly SettingsProtector _protector = new("test-secret-key-at-least-32-bytes-long!!");

    public void Dispose() => _db.Dispose();

    private async Task<(User admin, User dean, User instructor)> SeedAsync()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());
        var admin = await _db.Users.SingleAsync(u => u.IsSystemAdmin);
        var dean = await _db.Users.SingleAsync(u => u.Email == DbSeeder.DeanEmail);
        var instructor = new User { Email = "hoca@selcuk.edu.tr", PersonnelId = "30001", FullName = "Hoca", PasswordHash = "x" };
        _db.Users.Add(instructor);
        await _db.SaveChangesAsync();
        return (admin, dean, instructor);
    }

    private (SystemAdminController controller, AiRuntimeSettings ai) Controller(int actorId, string? envKey = null)
    {
        var services = new ServiceCollection().AddSingleton(_db).BuildServiceProvider();
        var ai = new AiRuntimeSettings(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new GeminiOptions { ApiKey = envKey }), _protector);
        var current = new FakeCurrentUser(actorId);
        var controller = new SystemAdminController(_db, current, new TemporaryPasswordService(_hasher),
            new AuditLogger(_db, current), ai, _protector, new StubGemini(ai),
            new BolognaSourceSettings(services.GetRequiredService<IServiceScopeFactory>()), new FakeBolognaClient(), new StubEnv());
        return (controller, ai);
    }

    private (SystemAdminController controller, BolognaSourceSettings source) BolognaController(int actorId, FakeBolognaClient client)
    {
        var services = new ServiceCollection().AddSingleton(_db).BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var ai = new AiRuntimeSettings(scopes, Options.Create(new GeminiOptions()), _protector);
        var source = new BolognaSourceSettings(scopes);
        var current = new FakeCurrentUser(actorId);
        var controller = new SystemAdminController(_db, current, new TemporaryPasswordService(_hasher),
            new AuditLogger(_db, current), ai, _protector, new StubGemini(ai), source, client, new StubEnv());
        return (controller, source);
    }

    private static T OkValue<T>(ActionResult<T> result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result.Result).Value);
    private static IReadOnlyList<T> OkList<T>(ActionResult<IReadOnlyList<T>> result) =>
        Assert.IsAssignableFrom<IReadOnlyList<T>>(Assert.IsType<OkObjectResult>(result.Result).Value);

    [Fact]
    public async Task Bologna_address_defaults_to_the_new_site_and_can_be_changed_without_code()
    {
        var (admin, _, _) = await SeedAsync();
        var (controller, source) = BolognaController(admin.Id, new FakeBolognaClient());

        var initial = OkValue(await controller.GetBolognaSettings(default));
        Assert.Equal(("https://bolognayeni.selcuk.edu.tr", true), (initial.BaseUrl, initial.IsDefault));

        var saved = OkValue(await controller.UpdateBolognaSettings(new UpdateBolognaSourceRequest { BaseUrl = "  HTTPS://Bologna-Yedek.Selcuk.edu.tr/ " }, default));
        Assert.Equal(("https://bologna-yedek.selcuk.edu.tr", false), (saved.BaseUrl, saved.IsDefault));
        Assert.Equal("https://bologna-yedek.selcuk.edu.tr", source.BaseUrl); // cache refreshed, no restart
        Assert.Equal(admin.FullName, saved.UpdatedBy);

        var log = await _db.AuditLogs.SingleAsync(a => a.Action == AuditActions.SystemSettingChanged);
        Assert.Contains("bolognayeni.selcuk.edu.tr", log.OldValuesJson);
        Assert.Contains("bologna-yedek.selcuk.edu.tr", log.NewValuesJson);

        // Saving the same address again changes nothing and adds no audit entry.
        OkValue(await controller.UpdateBolognaSettings(new UpdateBolognaSourceRequest { BaseUrl = "https://bologna-yedek.selcuk.edu.tr/" }, default));
        Assert.Equal(1, await _db.AuditLogs.CountAsync(a => a.Action == AuditActions.SystemSettingChanged));

        var reset = OkValue(await controller.UpdateBolognaSettings(new UpdateBolognaSourceRequest { BaseUrl = "" }, default));
        Assert.Equal(("https://bolognayeni.selcuk.edu.tr", true), (reset.BaseUrl, reset.IsDefault));
        Assert.False(await _db.SystemSettings.AnyAsync(s => s.Key == BolognaSourceSettings.BaseUrlSetting));
        OkValue(await controller.UpdateBolognaSettings(new UpdateBolognaSourceRequest { BaseUrl = "" }, default));
        Assert.Equal(2, await _db.AuditLogs.CountAsync(a => a.Action == AuditActions.SystemSettingChanged));
    }

    [Theory]
    [InlineData("http://127.0.0.1", "Yerel veya özel ağ")]
    [InlineData("http://192.168.1.10", "Yerel veya özel ağ")]
    [InlineData("https://bologna.selcuk.edu.tr/?x=1", "soru işareti")]
    [InlineData("ftp://bologna.selcuk.edu.tr", "http:// veya https://")]
    [InlineData("https://a:b@bologna.selcuk.edu.tr", "kullanıcı adı")]
    public void Bologna_address_errors_say_why(string input, string expected)
    {
        Assert.False(BolognaSourceSettings.TryNormalize(input, out _, out var error));
        Assert.Contains(expected, error);
    }

    [Theory]
    [InlineData("ftp://bologna.selcuk.edu.tr")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://bologna.selcuk.edu.tr/?x=1")]
    [InlineData("https://bologna.selcuk.edu.tr/#a")]
    [InlineData("https://kullanici:sifre@bologna.selcuk.edu.tr")]
    [InlineData("http://localhost:5000")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://169.254.169.254/latest")]
    [InlineData("http://10.0.0.5")]
    [InlineData("http://192.168.1.10")]
    [InlineData("http://172.16.0.1")]
    [InlineData("http://[::1]")]
    [InlineData("http://sunucu.internal")]
    [InlineData("bologna")]
    public async Task Bologna_address_rejects_unsafe_or_invalid_values(string value)
    {
        var (admin, _, _) = await SeedAsync();
        var (controller, source) = BolognaController(admin.Id, new FakeBolognaClient());

        var result = await controller.UpdateBolognaSettings(new UpdateBolognaSourceRequest { BaseUrl = value }, default);

        Assert.IsNotType<OkObjectResult>(result.Result);
        Assert.Equal(BolognaSourceSettings.DefaultBaseUrl, source.BaseUrl);
        Assert.False(await _db.AuditLogs.AnyAsync(a => a.Action == AuditActions.SystemSettingChanged));
    }

    [Theory]
    [InlineData("bolognayeni.selcuk.edu.tr", "https://bolognayeni.selcuk.edu.tr")]
    [InlineData("https://bolognayeni.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler", "https://bolognayeni.selcuk.edu.tr")]
    [InlineData("https://www.selcuk.edu.tr/bologna/", "https://www.selcuk.edu.tr/bologna")]
    [InlineData("http://bologna.selcuk.edu.tr:8080", "http://bologna.selcuk.edu.tr:8080")]
    public void Bologna_address_is_normalized(string input, string expected) =>
        Assert.Equal(expected, BolognaSourceSettings.Normalize(input));

    [Fact]
    public async Task Bologna_connection_test_reads_a_course_list_from_the_typed_address_without_saving()
    {
        var (admin, _, _) = await SeedAsync();
        var client = new FakeBolognaClient
        {
            ListHtml = FakeBolognaClient.List((1, "3301151", "MATEMATİK-1", "a1", 6, true), (2, "3301251", "MATEMATİK-2", "a2", 6, true))
        };
        var (controller, source) = BolognaController(admin.Id, client);

        var ok = OkValue(await controller.TestBologna(new TestBolognaSourceRequest { BaseUrl = "https://bologna-yedek.selcuk.edu.tr/" }, default));
        Assert.True(ok.Success);
        Assert.Equal(2, ok.CourseCount);
        Assert.Contains("https://bologna-yedek.selcuk.edu.tr", ok.Message);
        Assert.Equal("teknoloji_fakultesi-bilgisayar_muhendisligi", ok.ProgramId); // first department with a program id
        Assert.Equal("https://bologna-yedek.selcuk.edu.tr", Assert.Single(client.RequestedBaseUrls));
        Assert.Equal(BolognaSourceSettings.DefaultBaseUrl, source.BaseUrl);
        Assert.False(await _db.SystemSettings.AnyAsync(s => s.Key == BolognaSourceSettings.BaseUrlSetting));

        client.ListHtml = "<html>Sayfa bulunamadı</html>";
        var unreadable = OkValue(await controller.TestBologna(new TestBolognaSourceRequest(), default));
        Assert.False(unreadable.Success);
        Assert.Contains("okunamadı", unreadable.Message);

        client.ListUnavailable = true;
        var down = OkValue(await controller.TestBologna(new TestBolognaSourceRequest(), default));
        Assert.False(down.Success);
        Assert.Contains("ulaşılamadı", down.Message);

        Assert.IsNotType<OkObjectResult>((await controller.TestBologna(new TestBolognaSourceRequest { BaseUrl = "http://127.0.0.1" }, default)).Result);
    }

    [Fact]
    public void Controller_requires_system_admin_policy()
    {
        var attr = typeof(SystemAdminController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single();
        Assert.Equal(Policies.SystemAdmin, attr.Policy);
    }

    [Fact]
    public async Task Initial_admin_has_no_academic_role()
    {
        var (admin, _, _) = await SeedAsync();
        Assert.True(admin.MustChangePassword);
        Assert.False(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == admin.Id));
        Assert.False(await _db.OfferingStaff.AnyAsync(s => s.UserId == admin.Id));
    }

    [Fact]
    public async Task Creates_faculty_management_account_with_temporary_password()
    {
        var (admin, _, _) = await SeedAsync();
        var (c, _) = Controller(admin.Id);

        var result = await c.CreateAccount(new CreateManagerRequest
        {
            FullName = "Yeni Dekan", Email = "Yeni.Dekan@selcuk.edu.tr", PersonnelId = "40001", Role = "FacultyManagement"
        }, default);

        var body = Assert.IsType<CreateUserResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.False(string.IsNullOrEmpty(body.TemporaryPassword));
        var user = await _db.Users.SingleAsync(u => u.Email == "yeni.dekan@selcuk.edu.tr");
        Assert.True(user.MustChangePassword);
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == user.Id && a.Role == OrgRole.FacultyManagement && a.RevokedAt == null));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditActions.AdminManagerCreated && a.ActorUserId == admin.Id));
    }

    [Fact]
    public async Task Resets_only_manager_passwords()
    {
        var (admin, dean, instructor) = await SeedAsync();
        var (c, _) = Controller(admin.Id);

        var ok = await c.ResetPassword(dean.Id, default);
        Assert.IsType<OkObjectResult>(ok.Result);
        Assert.True((await _db.Users.SingleAsync(u => u.Id == dean.Id)).MustChangePassword);

        var denied = await c.ResetPassword(instructor.Id, default);
        Assert.Equal(403, Assert.IsAssignableFrom<ObjectResult>(denied.Result).StatusCode);
    }

    [Fact]
    public async Task Last_faculty_management_account_cannot_lose_role()
    {
        var (admin, dean, _) = await SeedAsync();
        var (c, _) = Controller(admin.Id);
        var result = await c.SetFacultyManagement(dean.Id, new SetFacultyManagementRequest { Enabled = false }, default);
        Assert.Equal(409, Assert.IsAssignableFrom<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Ai_key_is_stored_encrypted_and_never_returned()
    {
        var (admin, _, _) = await SeedAsync();
        var (c, ai) = Controller(admin.Id);
        const string key = "AIzaSyTEST-1234567890-abcdefWXYZ";

        var result = await c.UpdateAiSettings(new UpdateAiSettingsRequest { ApiKey = key, Model = "gemini-test" }, default);
        var dto = Assert.IsType<AiSettingsDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

        Assert.Equal("AdminScreen", dto.KeySource);
        Assert.EndsWith("WXYZ", dto.MaskedKey);
        Assert.DoesNotContain("AIzaSyTEST", dto.MaskedKey);
        var stored = await _db.SystemSettings.SingleAsync(s => s.Key == AiRuntimeSettings.ApiKeySetting);
        Assert.DoesNotContain(key, stored.Value);
        Assert.True(stored.IsSecret);
        Assert.Equal(key, ai.ApiKey);
        Assert.Equal("gemini-test", ai.Model);
        var log = await _db.AuditLogs.SingleAsync(a => a.Action == AuditActions.SystemSettingChanged);
        Assert.DoesNotContain(key, log.NewValuesJson ?? string.Empty);

        await c.UpdateAiSettings(new UpdateAiSettingsRequest { ClearKey = true }, default);
        Assert.Null(ai.ApiKey);
    }

    [Fact]
    public async Task Admin_screen_key_takes_precedence_and_environment_key_is_the_fallback()
    {
        var (admin, _, _) = await SeedAsync();
        var (c, ai) = Controller(admin.Id, envKey: "env-key-value-1234567890");
        Assert.Equal(AiKeySource.Environment, ai.KeySource);
        Assert.Equal("env-key-value-1234567890", ai.ApiKey);

        await c.UpdateAiSettings(new UpdateAiSettingsRequest { ApiKey = "AIzaSyTEST-1234567890-abcdefWXYZ" }, default);
        Assert.Equal(AiKeySource.AdminScreen, ai.KeySource);
        Assert.Equal("AIzaSyTEST-1234567890-abcdefWXYZ", ai.ApiKey);

        await c.UpdateAiSettings(new UpdateAiSettingsRequest { ClearKey = true }, default);
        Assert.Equal(AiKeySource.Environment, ai.KeySource);
        Assert.Equal("env-key-value-1234567890", ai.ApiKey);
    }

    private async Task<(Department fromBologna, Department noProgram, Department down)> AddHeadlessDepartmentsAsync()
    {
        var facultyId = await _db.Faculties.Select(f => f.Id).FirstAsync();
        var fromBologna = new Department { FacultyId = facultyId, Code = "YZM", Name = "Yazılım Mühendisliği", BolognaProgramId = "p-yzm" };
        var noProgram = new Department { FacultyId = facultyId, Code = "ZZZ", Name = "Zeta Bölümü" };
        var down = new Department { FacultyId = facultyId, Code = "ABC", Name = "Alfa Bölümü", BolognaProgramId = "p-down" };
        _db.Departments.AddRange(fromBologna, noProgram, down);
        await _db.SaveChangesAsync();
        return (fromBologna, noProgram, down);
    }

    [Fact]
    public async Task Department_heads_list_prefills_from_Bologna_when_published_otherwise_manual()
    {
        var (admin, _, _) = await SeedAsync();
        var (fromBologna, noProgram, down) = await AddHeadlessDepartmentsAsync();
        var client = new FakeBolognaClient();
        client.About["p-yzm"] = "<p>Bölüm Başkanı: Prof. Dr. Ayşe ÇELİK</p><p>ayse.celik@selcuk.edu.tr</p>";
        client.FailingAbout.Add("p-down");
        var (controller, _) = BolognaController(admin.Id, client);

        var rows = OkList(await controller.DepartmentHeads(default));

        var bologna = rows.Single(r => r.DepartmentId == fromBologna.Id);
        Assert.Equal((DepartmentHeadSource.Bologna, "Ayşe ÇELİK", "Prof. Dr.", "ayse.celik@selcuk.edu.tr"),
            (bologna.Source, bologna.FullName, bologna.Title, bologna.Email));
        Assert.Equal(DepartmentHeadSource.NoProgram, rows.Single(r => r.DepartmentId == noProgram.Id).Source);
        Assert.Equal(DepartmentHeadSource.Unavailable, rows.Single(r => r.DepartmentId == down.Id).Source);

        // Seeded departments with a head show it instead of a form.
        var bm = rows.Single(r => r.DepartmentName == "Bilgisayar Mühendisliği");
        Assert.Equal(DepartmentHeadSource.HasHead, bm.Source);
        Assert.False(string.IsNullOrEmpty(bm.CurrentHeadEmail));
        Assert.Null(bm.FullName);
    }

    [Fact]
    public async Task Department_head_without_Bologna_info_is_marked_for_manual_entry()
    {
        var (admin, _, _) = await SeedAsync();
        var (fromBologna, _, _) = await AddHeadlessDepartmentsAsync();
        var (controller, _) = BolognaController(admin.Id, new FakeBolognaClient()); // empty "Hakkında" page

        var row = OkList(await controller.DepartmentHeads(default)).Single(r => r.DepartmentId == fromBologna.Id);

        Assert.Equal((DepartmentHeadSource.NotOnBologna, (string?)null), (row.Source, row.FullName));
    }

    [Fact]
    public async Task Creating_a_department_head_opens_the_account_and_assigns_the_department()
    {
        var (admin, _, _) = await SeedAsync();
        var (dept, _, _) = await AddHeadlessDepartmentsAsync();
        var (controller, _) = BolognaController(admin.Id, new FakeBolognaClient());
        var request = new CreateDepartmentHeadRequest
        {
            DepartmentId = dept.Id, FullName = " Ayşe Çelik ", Title = "Prof. Dr.", Email = "Ayse.Celik@selcuk.edu.tr", PersonnelId = "40001"
        };

        var created = OkValue(await controller.CreateDepartmentHead(request, default));

        Assert.Equal(("ayse.celik@selcuk.edu.tr", "Ayşe Çelik", dept.Id), (created.User.Email, created.User.FullName, created.User.HomeDepartmentId));
        Assert.Equal([dept.Id], created.User.HeadOfDepartmentIds);
        Assert.False(string.IsNullOrEmpty(created.TemporaryPassword));
        var user = await _db.Users.SingleAsync(u => u.Id == created.User.Id);
        Assert.True(user.MustChangePassword);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditActions.OrgRoleAssigned));

        var account = OkList(await controller.Accounts(default)).Single(a => a.Id == user.Id);
        Assert.Equal(["Yazılım Mühendisliği"], account.HeadOfDepartments);
        Assert.Equal(DepartmentHeadSource.HasHead,
            OkList(await controller.DepartmentHeads(default)).Single(r => r.DepartmentId == dept.Id).Source);

        // A second head for the same department is refused.
        request.Email = "baska@selcuk.edu.tr";
        request.PersonnelId = "40002";
        var second = await controller.CreateDepartmentHead(request, default);
        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsAssignableFrom<ObjectResult>(second.Result).StatusCode);
        Assert.False(await _db.Users.AnyAsync(u => u.Email == "baska@selcuk.edu.tr"));
    }

    [Fact]
    public async Task System_admin_deletes_manager_accounts_only_and_keeps_the_last_dean()
    {
        var (admin, dean, instructor) = await SeedAsync();
        var (controller, _) = Controller(admin.Id);

        static int? Status(IActionResult r) => r is NoContentResult ? 204 : (r as ObjectResult)?.StatusCode;
        Assert.Equal(StatusCodes.Status403Forbidden, Status(await controller.DeleteAccount(instructor.Id, default)));
        Assert.Equal(StatusCodes.Status409Conflict, Status(await controller.DeleteAccount(admin.Id, default)));

        var deans = await _db.UserRoleAssignments.Where(a => a.Role == OrgRole.FacultyManagement && a.RevokedAt == null)
            .Select(a => a.UserId).Distinct().ToListAsync();
        Assert.Equal([dean.Id], deans); // the only Dekanlık account cannot be deleted
            Assert.Equal(StatusCodes.Status409Conflict, Status(await controller.DeleteAccount(dean.Id, default)));

        var created = OkValue(await controller.CreateAccount(new CreateManagerRequest
        {
            FullName = "Yanlış Hesap", Email = "yanlis@selcuk.edu.tr", PersonnelId = "77777", Role = "FacultyManagement"
        }, default));
        Assert.Equal(204, Status(await controller.DeleteAccount(created.User.Id, default)));
        Assert.False(await _db.Users.AnyAsync(u => u.Id == created.User.Id));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditActions.UserDeleted && a.EntityId == created.User.Id.ToString()));
    }

    [Fact]
    public void Protector_rejects_values_encrypted_with_another_key()
    {
        var other = new SettingsProtector("another-secret-key-at-least-32-bytes!!");
        var cipher = _protector.Protect("gizli");
        Assert.Equal("gizli", _protector.Unprotect(cipher));
        Assert.Null(other.Unprotect(cipher));
    }

    private sealed class StubGemini(AiRuntimeSettings ai) : IGeminiClient
    {
        public bool IsConfigured => ai.ApiKey is not null;
        public string Model => ai.Model;
        public Task<GeminiResponse> GenerateJsonAsync(GeminiRequest request, CancellationToken ct) =>
            Task.FromResult(new GeminiResponse("{\"durum\":\"tamam\"}", Model, null));
    }

    private sealed class StubEnv : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "SelcukSDS";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Test";
    }
}
