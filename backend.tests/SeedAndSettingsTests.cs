using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class SeedAndSettingsTests : IDisposable
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);
    private readonly AppDbContext _db;

    public SeedAndSettingsTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-controllers-{Guid.NewGuid()}")
            .Options;
        _db = new AppDbContext(options);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task DbSeeder_Demo_IsIdempotent_AndCreatesOrganisation()
    {
        var options = new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" };
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, options);
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, options);

        Assert.Single(await _db.Faculties.ToListAsync());
        // All five Technology Faculty departments, each with its Bologna program id.
        Assert.Equal(5, await _db.Departments.CountAsync());
        Assert.False(await _db.Departments.AnyAsync(d => d.BolognaProgramId == null));
        // Dean, BM head, two instructors, one demo head for each of the other four departments and the system admin.
        Assert.Equal(9, await _db.Users.CountAsync());
        Assert.Single(await _db.Users.Where(u => u.IsSystemAdmin).ToListAsync());
        Assert.Equal(5, await _db.UserRoleAssignments.CountAsync(a => a.Role == OrgRole.DepartmentHead && a.RevokedAt == null));
        Assert.Single(await _db.AcademicTerms.Where(t => t.Status == TermStatus.Active).ToListAsync());

        var dean = await _db.Users.SingleAsync(u => u.Email == DbSeeder.DeanEmail);
        Assert.True(_hasher.Verify("DemoPass2026!", dean.PasswordHash));
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == dean.Id && a.Role == OrgRole.FacultyManagement));

        var head = await _db.Users.SingleAsync(u => u.Email == DbSeeder.DepartmentHeadEmail);
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == head.Id && a.Role == OrgRole.DepartmentHead));

        Assert.Equal(2, await _db.CourseOfferings.CountAsync());
        Assert.Equal(4, await _db.OfferingStaff.CountAsync());
        Assert.Single(await _db.OpticalFormSettings.ToListAsync());
        Assert.Single(await _db.GradingRules.ToListAsync());
    }

    [Fact]
    public async Task DbSeeder_Production_CreatesDeanAndAllDepartmentHeads_WithForcedPasswordChange()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = false });
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = false });

        var users = await _db.Users.OrderBy(u => u.Id).ToListAsync();
        // Dean, one head per Technology department and the system admin.
        Assert.Equal(7, users.Count);
        Assert.Equal((DbSeeder.DeanEmail, DbSeeder.DeanName, DbSeeder.DeanTitle), (users[0].Email, users[0].FullName, users[0].Title));
        Assert.True(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == users[0].Id && a.Role == OrgRole.FacultyManagement && a.RevokedAt == null));
        foreach (var (code, email, name, _) in DbSeeder.InitialDepartmentHeads)
        {
            var dept = await _db.Departments.SingleAsync(d => d.Code == code);
            var head = await _db.UserRoleAssignments.Where(a => a.DepartmentId == dept.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                .Select(a => a.User).SingleAsync();
            Assert.Equal((email, name, (int?)dept.Id), (head.Email, head.FullName, head.HomeDepartmentId));
        }

        // Madde 12: ilk Sistem Admini akademik rol almaz.
        var admin = users.Single(u => u.IsSystemAdmin);
        Assert.Equal("sistem.admin@selcuk.edu.tr", admin.Email);
        Assert.False(await _db.UserRoleAssignments.AnyAsync(a => a.UserId == admin.Id));
        Assert.All(users, u => Assert.True(u.MustChangePassword));
        // Kurulum hesaplarının geçici şifresi süre dolmasıyla kilitlenmez.
        Assert.All(users, u => Assert.Null(u.TempPasswordExpiresAt));
        Assert.Empty(await _db.AcademicTerms.ToListAsync());
        Assert.Empty(await _db.CourseOfferings.ToListAsync());
    }

    [Fact]
    public async Task DbSeeder_Production_DoesNotReopenADeanOrHeadDeletedLater()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());
        var removed = await _db.Users.Where(u => u.Email == DbSeeder.DeanEmail || u.Email == "basciftci@selcuk.edu.tr").ToListAsync();
        _db.UserRoleAssignments.RemoveRange(_db.UserRoleAssignments.Where(a => removed.Select(u => u.Id).Contains(a.UserId)));
        _db.Users.RemoveRange(removed);
        await _db.SaveChangesAsync();

        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());

        Assert.False(await _db.Users.AnyAsync(u => u.Email == DbSeeder.DeanEmail || u.Email == "basciftci@selcuk.edu.tr"));
        Assert.Equal(5, await _db.Departments.CountAsync());
    }

    [Fact]
    public async Task DbSeeder_Production_UsesInitialPasswordFromEnvironment()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance,
            new SeedOptions { InitialPassword = "Ilk-Kurulum-2026", InitialDepartmentHeads = false, InitialSystemAdminEmail = "" });

        var dean = Assert.Single(await _db.Users.ToListAsync());
        Assert.True(_hasher.Verify("Ilk-Kurulum-2026", dean.PasswordHash));
        Assert.True(dean.MustChangePassword);
    }

    [Fact]
    public async Task DbSeeder_DemoWithoutPassword_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = true }));

    [Fact]
    public async Task GradingRulesController_SetsMakeupWeightEqualToFinalWeight_AndValidatesSum100()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());
        var controller = new GradingRulesController(_db, NullLogger<GradingRulesController>.Instance,
            new SelcukSDS.Api.Services.Audit.AuditLogger(_db, new SelcukSDS.Tests.TestSupport.FakeCurrentUser(1)),
            new SelcukSDS.Tests.TestSupport.FakeCurrentUser(1));

        var updateOk = await controller.Update(new UpdateGradingRuleRequest
        {
            MidtermWeight = 35,
            FinalWeight = 65,
            MakeupWeight = 10 // Yok sayılmalı ve FinalWeight (65) olmalı
        }, CancellationToken.None);

        var dto = Assert.IsType<OkObjectResult>(updateOk.Result).Value as GradingRuleDto;
        Assert.NotNull(dto);
        Assert.Equal(35, dto!.MidtermWeight);
        Assert.Equal(65, dto.FinalWeight);
        Assert.Equal(65, dto.MakeupWeight);

        var invalid = await controller.Update(new UpdateGradingRuleRequest
        {
            MidtermWeight = 50,
            FinalWeight = 60
        }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(invalid.Result);
    }

    [Fact]
    public async Task OpticalSettingsController_ManagesTemplates_SetActive_AndUpdatesOneBasedIndices()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());
        var controller = new OpticalSettingsController(_db, NullLogger<OpticalSettingsController>.Instance);

        var listResult = await controller.ListTemplates(CancellationToken.None);
        var templates = Assert.IsType<OkObjectResult>(listResult.Result).Value as IReadOnlyList<OpticalFormTemplateDto>;
        Assert.NotNull(templates);
        Assert.Single(templates!);

        var createdResult = await controller.CreateTemplate(new SaveOpticalFormTemplateRequest
        {
            Name = "Özel Mühendislik Formu",
            IsActive = true,
            StudentNoStart = 1,
            StudentNoEnd = 10,
            ExamTypeCol = 11,
            FullNameStart = 12,
            FullNameEnd = 35,
            BookletCol = 36,
            AnswersStart = 37,
            QuestionCount = 25
        }, CancellationToken.None);

        var createdDto = Assert.IsType<CreatedResult>(createdResult.Result).Value as OpticalFormTemplateDto;
        Assert.NotNull(createdDto);
        Assert.Equal("Özel Mühendislik Formu", createdDto!.Name);
        Assert.True(createdDto.IsActive);
        Assert.Equal(61, createdDto.AnswersEnd);

        var setActiveResult = await controller.SetActive(templates[0].Id, CancellationToken.None);
        var activeDto = Assert.IsType<OkObjectResult>(setActiveResult.Result).Value as OpticalFormTemplateDto;
        Assert.NotNull(activeDto);
        Assert.True(activeDto!.IsActive);

        var deleteResult = await controller.DeleteTemplate(createdDto.Id, CancellationToken.None);
        Assert.IsType<NoContentResult>(deleteResult);
    }
}
