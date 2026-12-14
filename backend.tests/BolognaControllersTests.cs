using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class BolognaControllersTests
{
    private static BolognaImportsController Imports(OrgFixture f, int actorId, FakeBolognaClient client)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(f.Db, user);
        return new BolognaImportsController(f.Db, new AccessScopeService(f.Db, user),
            new BolognaImportService(f.Db, client, audit, user, new OutcomeSetService(f.Db, audit, user)));
    }

    private static CatalogCoursesController Catalog(OrgFixture f, int actorId)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(f.Db, user);
        return new CatalogCoursesController(f.Db, new AccessScopeService(f.Db, user), audit, new OutcomeSetService(f.Db, audit, user));
    }

    private static OfferingsController Offerings(OrgFixture f, int actorId) =>
        UsersAndOfferingsControllersTests.CreateOfferingsController(f, actorId);

    private static (int Status, string? Code) Problem<T>(ActionResult<T> result)
    {
        var obj = Assert.IsType<ObjectResult>(result.Result);
        var problem = Assert.IsAssignableFrom<ProblemDetails>(obj.Value);
        return (obj.StatusCode!.Value, problem.Extensions.TryGetValue("code", out var code) ? code?.ToString() : null);
    }

    private static CreateOutcomeSetRequest Request(params string[] descriptions) => new()
    {
        Note = "elle",
        Outcomes = descriptions.Select(d => new OutcomeInput { Description = d }).ToList()
    };

    [Fact]
    public async Task Other_department_head_gets_403_and_own_head_reaches_the_service()
    {
        var f = await OrgFixture.CreateAsync();
        var client = new FakeBolognaClient { ListUnavailable = true };

        var foreign = await Imports(f, f.HeadEemId, client).Start(f.BmId, default);
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(foreign));

        var own = await Imports(f, f.HeadBmId, client).Start(f.BmId, default);
        Assert.Equal((400, "BOLOGNA_PROGRAM_MISSING"), Problem(own));
    }

    [Fact]
    public async Task Start_while_a_batch_is_open_returns_409_with_the_open_batch_id()
    {
        var f = await OrgFixture.CreateAsync();
        (await f.Db.Departments.SingleAsync(d => d.Id == f.BmId)).BolognaProgramId = "bilgisayar-muhendisligi";
        var open = new BolognaImportBatch
        {
            DepartmentId = f.BmId, ProgramId = "bilgisayar-muhendisligi", Status = ImportBatchStatus.Fetching,
            StartedById = f.HeadBmId, StartedAt = DateTime.UtcNow
        };
        f.Db.BolognaImportBatches.Add(open);
        await f.Db.SaveChangesAsync();

        var result = await Imports(f, f.HeadBmId, new FakeBolognaClient()).Start(f.BmId, default);

        Assert.Equal((409, "IMPORT_IN_PROGRESS"), Problem(result));
        var problem = (ProblemDetails)((ObjectResult)result.Result!).Value!;
        Assert.Equal(open.Id, problem.Extensions["batchId"]);

        // Extensions are flattened into the JSON body next to "code".
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(open.Id, json.RootElement.GetProperty("batchId").GetInt32());
        Assert.Equal("IMPORT_IN_PROGRESS", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Batch_endpoints_return_404_for_unknown_batch_and_403_for_other_department()
    {
        var f = await OrgFixture.CreateAsync();
        var batch = new BolognaImportBatch
        {
            DepartmentId = f.BmId, ProgramId = "bm", Status = ImportBatchStatus.Fetching, StartedById = f.HeadBmId, StartedAt = DateTime.UtcNow
        };
        f.Db.BolognaImportBatches.Add(batch);
        await f.Db.SaveChangesAsync();
        var client = new FakeBolognaClient();

        Assert.Equal(404, Problem(await Imports(f, f.HeadBmId, client).Get(batch.Id + 100, default)).Status);
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Imports(f, f.HeadEemId, client).Get(batch.Id, default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Imports(f, f.HeadEemId, client).SkipFailed(batch.Id, default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Imports(f, f.ResponsibleId, client).Apply(batch.Id, default)));

        // Dekanlık Bölüm Paneli işlerine (Bologna aktarımı) erişemez.
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Imports(f, f.DeanId, client).SkipFailed(batch.Id, default)));

        var skipped = await Imports(f, f.HeadBmId, client).SkipFailed(batch.Id, default);
        Assert.IsType<OkObjectResult>(skipped.Result);
    }

    [Fact]
    public async Task Upgrade_is_forbidden_for_assistant_and_term_locked_when_closed()
    {
        var f = await OrgFixture.CreateAsync();

        var assistant = await Offerings(f, f.AssistantId).UpgradeOutcomeSet(f.ActiveOfferingId, default);
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(assistant));

        // Without TermStatus in the AccessTarget this would be 403, not 409.
        var closed = await Offerings(f, f.ResponsibleId).UpgradeOutcomeSet(f.ClosedOfferingId, default);
        Assert.Equal((409, "TERM_LOCKED"), Problem(closed));

        var headClosed = await Offerings(f, f.HeadBmId).UpgradeOutcomeSet(f.ArchivedOfferingId, default);
        Assert.Equal((409, "TERM_LOCKED"), Problem(headClosed));

        var foreignHead = await Offerings(f, f.HeadEemId).UpgradeOutcomeSet(f.ActiveOfferingId, default);
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(foreignHead));
    }

    [Fact]
    public async Task Head_upgrades_active_offering_to_the_latest_set()
    {
        var f = await OrgFixture.CreateAsync();
        var courseId = (await f.Db.CourseOfferings.SingleAsync(o => o.Id == f.ActiveOfferingId)).CourseId;

        var none = await Offerings(f, f.HeadBmId).UpgradeOutcomeSet(f.ActiveOfferingId, default);
        Assert.Equal((409, "NO_NEWER_OUTCOME_SET"), Problem(none));

        var created = Assert.IsType<LearningOutcomeSetDto>(Assert.IsType<OkObjectResult>(
            (await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("Çıktı"), default)).Result).Value);

        var upgraded = await Offerings(f, f.HeadBmId).UpgradeOutcomeSet(f.ActiveOfferingId, default);
        var dto = Assert.IsType<OfferingOutcomeSetDto>(Assert.IsType<OkObjectResult>(upgraded.Result).Value);
        Assert.Equal(created.Id, dto.OutcomeSetId);

        var offering = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(
            (await Offerings(f, f.HeadBmId).Get(f.ActiveOfferingId, default)).Result).Value);
        Assert.Equal((created.Id, 1, 1), (offering.OutcomeSetId, offering.OutcomeSetVersionNo, offering.LatestOutcomeSetVersionNo));
    }

    [Fact]
    public async Task New_offering_is_pinned_to_the_latest_outcome_set()
    {
        var f = await OrgFixture.CreateAsync();
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "EEM201");
        await Catalog(f, f.HeadEemId).CreateOutcomeSet(course.Id, Request("v1"), default);
        var v2 = Assert.IsType<LearningOutcomeSetDto>(Assert.IsType<OkObjectResult>(
            (await Catalog(f, f.HeadEemId).CreateOutcomeSet(course.Id, Request("v2"), default)).Result).Value);
        var draft = new AcademicTerm
        {
            FacultyId = f.FacultyId, AcademicYear = "2027-2028", Season = TermSeason.Fall, Status = TermStatus.Draft,
            StartDate = new DateOnly(2027, 9, 1), EndDate = new DateOnly(2028, 1, 31)
        };
        f.Db.AcademicTerms.Add(draft);
        await f.Db.SaveChangesAsync();

        var result = await Offerings(f, f.HeadEemId).Create(new CreateOfferingRequest { CourseId = course.Id, TermId = draft.Id }, default);

        var offering = Assert.IsType<OfferingDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal((v2.Id, 2, 2), (offering.OutcomeSetId, offering.OutcomeSetVersionNo, offering.LatestOutcomeSetVersionNo));
    }

    [Fact]
    public async Task Manual_outcome_set_requires_catalog_permission_and_is_listed_newest_first()
    {
        var f = await OrgFixture.CreateAsync();
        var courseId = (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).Id;

        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Catalog(f, f.HeadEemId).CreateOutcomeSet(courseId, Request("x"), default)));
        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Catalog(f, f.ResponsibleId).CreateOutcomeSet(courseId, Request("x"), default)));
        Assert.Equal(404, Problem(await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId + 100, Request("x"), default)).Status);
        Assert.Equal(400, Problem(await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("ok", "  "), default)).Status);

        Assert.Equal((403, "FORBIDDEN_SCOPE"), Problem(await Catalog(f, f.DeanId).CreateOutcomeSet(courseId, Request("x"), default)));

        await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("Birinci"), default);
        await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("İkinci A", "İkinci B"), default);

        // Reading is open to all staff, like the catalog list.
        var listed = await Catalog(f, f.AssistantId).OutcomeSets(courseId, default);
        var sets = Assert.IsAssignableFrom<IReadOnlyList<LearningOutcomeSetDto>>(Assert.IsType<OkObjectResult>(listed.Result).Value);
        Assert.Equal([2, 1], sets.Select(s => s.VersionNo));
        Assert.Equal(["DÖÇ1", "DÖÇ2"], sets[0].Outcomes.Select(o => o.Code));
        Assert.Equal("headbm", sets[0].CreatedByFullName);
        Assert.All(sets, s => Assert.Equal(OutcomeSetSource.Manual, s.Source));
        Assert.Equal(404, Problem(await Catalog(f, f.HeadBmId).OutcomeSets(courseId + 100, default)).Status);

        var catalog = Assert.IsAssignableFrom<IReadOnlyList<CatalogCourseDto>>(Assert.IsType<OkObjectResult>(
            (await Catalog(f, f.HeadBmId).List(f.BmId, null, default)).Result).Value);
        var course = Assert.Single(catalog);
        Assert.Equal((2, OutcomeSetSource.Manual), (course.LatestOutcomeVersionNo, course.LatestOutcomeSource));
    }

    [Fact]
    public async Task Concurrent_version_clash_on_manual_outcome_set_returns_409()
    {
        var clash = new VersionClashInterceptor();
        var f = await OrgFixture.CreateAsync(clash);
        var courseId = (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).Id;
        clash.Armed = true;

        var result = await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("Çıktı"), default);

        Assert.Equal(409, Problem(result).Status);
    }

    [Fact]
    public async Task Other_unique_violations_on_manual_outcome_set_are_not_swallowed()
    {
        var clash = new VersionClashInterceptor { ConstraintName = "IX_Something_Else" };
        var f = await OrgFixture.CreateAsync(clash);
        var courseId = (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).Id;
        clash.Armed = true;

        await Assert.ThrowsAsync<DbUpdateException>(() => Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, Request("Çıktı"), default));
    }

    [Fact]
    public async Task Department_update_stores_and_clears_the_bologna_program_id()
    {
        var f = await OrgFixture.CreateAsync();
        var controller = new DepartmentsController(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(f.DeanId)));

        var saved = await controller.Update(f.BmId,
            new SaveDepartmentRequest { Code = "BM", Name = "Bilgisayar Mühendisliği", BolognaProgramId = "bilgisayar-muhendisligi" }, default);
        var dto = Assert.IsType<DepartmentDto>(Assert.IsType<OkObjectResult>(saved.Result).Value);
        Assert.Equal("bilgisayar-muhendisligi", dto.BolognaProgramId);

        var cleared = await controller.Update(f.BmId, new SaveDepartmentRequest { Code = "BM", Name = "Bilgisayar Mühendisliği", BolognaProgramId = "" }, default);
        Assert.Null(Assert.IsType<DepartmentDto>(Assert.IsType<OkObjectResult>(cleared.Result).Value).BolognaProgramId);
    }

    [Theory]
    [InlineData("bilgisayar-muhendisligi", true)]
    [InlineData("bm_2024", true)]
    [InlineData("../x", false)]
    [InlineData("a/b", false)]
    [InlineData("A", false)]
    [InlineData("a b", false)]
    [InlineData("a?x=1", false)]
    [InlineData("a\n", false)]
    [InlineData(" bm", false)]
    public void Bologna_program_id_only_allows_a_safe_slug(string programId, bool valid)
    {
        var request = new SaveDepartmentRequest { Code = "BM", Name = "Bilgisayar Mühendisliği", BolognaProgramId = programId };
        var results = new List<ValidationResult>();

        var ok = Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);

        Assert.Equal(valid, ok);
        if (!valid) Assert.Contains(results, r => r.MemberNames.Contains(nameof(SaveDepartmentRequest.BolognaProgramId)));
    }

    public static TheoryData<string> ImportEndpoints() =>
        new() { "Start", "Current", "FetchDetails", "Get", "Decide", "Apply", "Discard", "SkipFailed" };

    private static bool IsBatchScoped(string endpoint) => endpoint is not ("Start" or "Current");

    /// <summary>Calls one endpoint; department endpoints get the department id, batch endpoints the batch id.</summary>
    private static async Task<IActionResult?> CallAsync(BolognaImportsController c, string endpoint, int departmentId, int batchId) => endpoint switch
    {
        "Start" => (await c.Start(departmentId, default)).Result,
        "Current" => (await c.Current(departmentId, default)).Result,
        "FetchDetails" => (await c.FetchDetails(batchId, 10, default)).Result,
        "Get" => (await c.Get(batchId, default)).Result,
        "Decide" => (await c.Decide(batchId, [], default)).Result,
        "Apply" => (await c.Apply(batchId, default)).Result,
        "Discard" => (await c.Discard(batchId, default)).Result,
        "SkipFailed" => (await c.SkipFailed(batchId, default)).Result,
        _ => throw new ArgumentOutOfRangeException(nameof(endpoint))
    };

    private static async Task<(OrgFixture F, int BatchId)> FixtureWithOpenBatchAsync()
    {
        var f = await OrgFixture.CreateAsync();
        var batch = new BolognaImportBatch
        {
            DepartmentId = f.BmId, ProgramId = "bm", Status = ImportBatchStatus.Fetching, StartedById = f.HeadBmId, StartedAt = DateTime.UtcNow
        };
        f.Db.BolognaImportBatches.Add(batch);
        await f.Db.SaveChangesAsync();
        return (f, batch.Id);
    }

    [Theory]
    [MemberData(nameof(ImportEndpoints))]
    public async Task Every_import_endpoint_rejects_foreign_head_and_unknown_batch(string endpoint)
    {
        var (f, batchId) = await FixtureWithOpenBatchAsync();
        var client = new FakeBolognaClient { ListUnavailable = true };

        var foreign = await CallAsync(Imports(f, f.HeadEemId, client), endpoint, f.BmId, batchId);
        Assert.Equal(403, Assert.IsType<ObjectResult>(foreign).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(await CallAsync(Imports(f, f.ResponsibleId, client), endpoint, f.BmId, batchId)).StatusCode);

        if (IsBatchScoped(endpoint))
        {
            var unknown = await CallAsync(Imports(f, f.HeadBmId, client), endpoint, f.BmId, batchId + 100);
            Assert.Equal(404, Assert.IsType<ObjectResult>(unknown).StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(ImportEndpoints))]
    public async Task Own_head_passes_the_guard_on_every_import_endpoint(string endpoint)
    {
        var (f, batchId) = await FixtureWithOpenBatchAsync();
        var result = await CallAsync(Imports(f, f.HeadBmId, new FakeBolognaClient { ListUnavailable = true }), endpoint, f.BmId, batchId);

        // The service may still answer 400/409, but never the guard's 403 or 404.
        var status = (result as ObjectResult)?.StatusCode ?? 200;
        Assert.NotEqual(403, status);
        Assert.NotEqual(404, status);
    }

    [Theory]
    [MemberData(nameof(ImportEndpoints))]
    public async Task Faculty_management_gets_403_on_every_import_endpoint(string endpoint)
    {
        var (f, batchId) = await FixtureWithOpenBatchAsync();
        var result = await CallAsync(Imports(f, f.DeanId, new FakeBolognaClient { ListUnavailable = true }), endpoint, f.BmId, batchId);

        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task Current_without_open_batch_is_ok_with_null_body()
    {
        // OkObjectResult(null) is written as HTTP 204: "no import in progress" (2B client maps it to null).
        var f = await OrgFixture.CreateAsync();

        var result = await Imports(f, f.HeadBmId, new FakeBolognaClient()).Current(f.BmId, default);

        Assert.Null(Assert.IsType<OkObjectResult>(result.Result).Value);
    }

    [Fact]
    public async Task Decide_rejects_oversized_or_null_decision_lists()
    {
        var (f, batchId) = await FixtureWithOpenBatchAsync();
        var controller = Imports(f, f.HeadBmId, new FakeBolognaClient());
        var tooMany = Enumerable.Range(1, BolognaImportsController.MaxDecisionsPerRequest + 1)
            .Select(i => new ItemDecisionRequest { ItemId = i, Decision = ImportDecision.Approved }).ToList();

        Assert.Equal(400, Problem(await controller.Decide(batchId, tooMany, default)).Status);
        Assert.Equal(400, Problem(await controller.Decide(batchId, [null!], default)).Status);
    }

    [Fact]
    public async Task Manual_outcome_set_with_null_outcome_element_is_400()
    {
        var f = await OrgFixture.CreateAsync();
        var courseId = (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).Id;
        var request = new CreateOutcomeSetRequest { Note = "elle", Outcomes = [new OutcomeInput { Description = "ok" }, null!] };

        var result = await Catalog(f, f.HeadBmId).CreateOutcomeSet(courseId, request, default);

        Assert.Equal(400, Problem(result).Status);
        Assert.False(await f.Db.LearningOutcomeSets.AnyAsync());
    }

    /// <summary>Simulates Postgres rejecting a new outcome set on a unique index (InMemory has no unique indexes).</summary>
    private sealed class VersionClashInterceptor : SaveChangesInterceptor
    {
        public bool Armed { get; set; }
        public string? ConstraintName { get; init; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Armed && eventData.Context is AppDbContext db &&
                db.ChangeTracker.Entries<LearningOutcomeSet>().Any(e => e.State == EntityState.Added))
            {
                var name = ConstraintName ?? db.UniqueIndexName<LearningOutcomeSet>(nameof(LearningOutcomeSet.CourseId), nameof(LearningOutcomeSet.VersionNo));
                throw new DbUpdateException("duplicate key",
                    new PostgresException("duplicate key value violates unique constraint", "ERROR", "ERROR",
                        PostgresErrorCodes.UniqueViolation, constraintName: name));
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
