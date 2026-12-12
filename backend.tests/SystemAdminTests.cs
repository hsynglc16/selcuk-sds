using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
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
            new AuditLogger(_db, current), ai, _protector, new StubGemini(ai), new StubEnv());
        return (controller, ai);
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
    public async Task Environment_key_takes_precedence()
    {
        var (admin, _, _) = await SeedAsync();
        var (c, ai) = Controller(admin.Id, envKey: "env-key-value-1234567890");
        await c.UpdateAiSettings(new UpdateAiSettingsRequest { ApiKey = "AIzaSyTEST-1234567890-abcdefWXYZ" }, default);
        Assert.Equal(AiKeySource.Environment, ai.KeySource);
        Assert.Equal("env-key-value-1234567890", ai.ApiKey);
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
