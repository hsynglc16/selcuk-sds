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
        // Dean, BM head, two instructors and one demo head for each of the other four departments.
        Assert.Equal(8, await _db.Users.CountAsync());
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
    public async Task DbSeeder_Production_CreatesOnlyDean_WithTemporaryPassword()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = false });

        var dean = Assert.Single(await _db.Users.ToListAsync());
        Assert.Equal(DbSeeder.DeanEmail, dean.Email);
        Assert.True(dean.MustChangePassword);
        Assert.NotNull(dean.TempPasswordExpiresAt);
        Assert.Empty(await _db.AcademicTerms.ToListAsync());
    }

    [Fact]
    public async Task DbSeeder_DemoWithoutPassword_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions { Demo = true }));

    [Fact]
    public async Task GradingRulesController_SetsMakeupWeightEqualToFinalWeight_AndValidatesSum100()
    {
        await DbSeeder.SeedAsync(_db, _hasher, NullLogger.Instance, new SeedOptions());
        var controller = new GradingRulesController(_db, NullLogger<GradingRulesController>.Instance);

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
