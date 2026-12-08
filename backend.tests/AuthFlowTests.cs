using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Kimlik doğrulama ve şifre sıfırlama akışlarının InMemory veritabanı ile uçtan uca testleri.</summary>
public class AuthFlowTests : IDisposable
{
    // Testleri hızlandırmak için düşük BCrypt maliyeti.
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);
    private readonly AppDbContext _db;
    private readonly AuthService _auth;
    private readonly PasswordResetService _resets;
    private readonly User _admin;
    private readonly User _instructor;

    public AuthFlowTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-tests-{Guid.NewGuid()}")
            .Options;
        _db = new AppDbContext(options);

        var jwt = Options.Create(new JwtOptions { Key = "test-signing-key-test-signing-key-123456" });
        _auth = new AuthService(_db, _hasher, new JwtTokenService(jwt), NullLogger<AuthService>.Instance);
        _resets = new PasswordResetService(_db, new TemporaryPasswordService(_hasher), new AuditLogger(_db, new FakeCurrentUser(null)), NullLogger<PasswordResetService>.Instance);

        _admin = AddUser("admin@selcuk.edu.tr", "10001", "admin10001*");
        _instructor = AddUser("ali@selcuk.edu.tr", "12345", "EskiSifre2026");
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenAndFlag()
    {
        var result = await _auth.LoginAsync(new LoginRequest { Email = "ADMIN@selcuk.edu.tr", Password = "admin10001*" });

        Assert.True(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.Value!.Token));
        Assert.False(result.Value.MustChangePassword);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Fails()
    {
        var result = await _auth.LoginAsync(new LoginRequest { Email = "admin@selcuk.edu.tr", Password = "yanlis" });
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ForgotPassword_CreatesSinglePendingRequest()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr"); // tekrar eden talep oluşturulmaz
        await _auth.RequestPasswordResetAsync("yok@selcuk.edu.tr"); // kayıtsız e-posta sessizce yok sayılır

        var pending = await _resets.ListAsync(PasswordResetStatus.Pending, null);
        var request = Assert.Single(pending);
        Assert.Equal(_instructor.Id, request.UserId);
    }

    [Fact]
    public async Task ApproveReset_IssuesRandomTemporaryPassword_AndForcesPasswordChange()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        var requestId = (await _resets.ListAsync(PasswordResetStatus.Pending, null)).Single().Id;

        var result = await _resets.ApproveAsync(requestId, _admin.Id);

        Assert.True(result.IsSuccess);
        var temporary = result.Value!.TemporaryPassword;
        Assert.NotEqual("ali12345*", temporary);
        Assert.Null(PasswordRules.Validate(temporary));
        Assert.Equal(PasswordResetStatus.Approved, result.Value.Request.Status);
        Assert.Equal(_admin.Id, result.Value.Request.ProcessedByUserId);

        var user = await _db.Users.SingleAsync(u => u.Id == _instructor.Id);
        Assert.True(user.MustChangePassword);
        Assert.DoesNotContain(temporary, user.PasswordHash);
        Assert.Single(await _db.AuditLogs.Where(a => a.Action == "PasswordResetIssued").ToListAsync());

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = temporary });
        Assert.True(login.IsSuccess);
        Assert.True(login.Value!.MustChangePassword);

        // Aynı talep ikinci kez işlenemez.
        var again = await _resets.ApproveAsync(requestId, _admin.Id);
        Assert.False(again.IsSuccess);
    }

    [Fact]
    public async Task Login_WithExpiredTemporaryPassword_FailsWithCode()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        var requestId = (await _resets.ListAsync(PasswordResetStatus.Pending, null)).Single().Id;
        var temporary = (await _resets.ApproveAsync(requestId, _admin.Id)).Value!.TemporaryPassword;

        var user = await _db.Users.SingleAsync(u => u.Id == _instructor.Id);
        user.TempPasswordExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = temporary });
        Assert.False(login.IsSuccess);
        Assert.Equal(ErrorCodes.TempPasswordExpired, login.Code);
    }

    [Fact]
    public async Task Login_WithInactiveUser_FailsWithGenericMessage()
    {
        _instructor.IsActive = false;
        await _db.SaveChangesAsync();

        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = "EskiSifre2026" });
        Assert.False(login.IsSuccess);
        Assert.Equal("E-posta veya şifre hatalı.", login.Error);
    }

    [Fact]
    public async Task RejectReset_KeepsPasswordUnchanged()
    {
        await _auth.RequestPasswordResetAsync("ali@selcuk.edu.tr");
        var requestId = (await _resets.ListAsync(PasswordResetStatus.Pending, null)).Single().Id;

        var result = await _resets.RejectAsync(requestId, _admin.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(PasswordResetStatus.Rejected, result.Value!.Status);
        var login = await _auth.LoginAsync(new LoginRequest { Email = "ali@selcuk.edu.tr", Password = "EskiSifre2026" });
        Assert.True(login.IsSuccess);
        Assert.False(login.Value!.MustChangePassword);
    }

    [Fact]
    public async Task ChangePassword_ClearsMustChangePasswordFlag()
    {
        _instructor.MustChangePassword = true;
        await _db.SaveChangesAsync();

        var result = await _auth.ChangePasswordAsync(_instructor.Id, new ChangePasswordRequest
        {
            CurrentPassword = "EskiSifre2026",
            NewPassword = "YeniSifre2027",
            ConfirmNewPassword = "YeniSifre2027"
        });

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.MustChangePassword);
        Assert.False((await _db.Users.FindAsync(_instructor.Id))!.MustChangePassword);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_Fails()
    {
        var result = await _auth.ChangePasswordAsync(_instructor.Id, new ChangePasswordRequest
        {
            CurrentPassword = "yanlis",
            NewPassword = "YeniSifre2027",
            ConfirmNewPassword = "YeniSifre2027"
        });

        Assert.False(result.IsSuccess);
    }

    private User AddUser(string email, string personnelId, string password)
    {
        var user = new User
        {
            Email = email,
            PersonnelId = personnelId,
            FullName = email,
            PasswordHash = _hasher.Hash(password)
        };
        _db.Users.Add(user);
        return user;
    }
}
