using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class BolognaImportServiceTests
{
    private static BolognaImportService Service(OrgFixture f, FakeBolognaClient client, int actorId = 0) =>
        Service(f.Db, client, actorId == 0 ? f.HeadBmId : actorId);

    private static BolognaImportService Service(AppDbContext db, FakeBolognaClient client, int actorId)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(db, user);
        return new BolognaImportService(db, client, audit, user, new OutcomeSetService(db, audit, user));
    }

    /// <summary>A second context on the same InMemory store (another request), optionally with interceptors.</summary>
    private static AppDbContext SecondContext(OrgFixture f, params IInterceptor[] interceptors)
    {
        var options = (DbContextOptions<AppDbContext>)f.Db.GetService<IDbContextOptions>();
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>(options).AddInterceptors(interceptors).Options);
    }

    /// <summary>Throws a Postgres unique violation on the first save that adds an entity of type <typeparamref name="T"/>.</summary>
    private sealed class UniqueViolationOnAdd<T>(string constraintName) : SaveChangesInterceptor where T : class
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<T>().Any(e => e.State == EntityState.Added))
            {
                throw new DbUpdateException("unique violation", new PostgresException(
                    "duplicate key value violates unique constraint", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
                    constraintName: constraintName));
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static async Task<int> ReadyBatchAsync(OrgFixture f, BolognaImportService service, ImportDecision decision = ImportDecision.Approved)
    {
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);
        var items = (await service.GetAsync(batchId, default)).Value!.Items;
        if (decision != ImportDecision.Pending)
        {
            await service.DecideAsync(batchId,
                items.Where(i => !i.IsBlocked).Select(i => new ItemDecisionRequest { ItemId = i.Id, Decision = decision }).ToList(), default);
        }

        return batchId;
    }

    private static async Task<FakeBolognaClient> SetupBmAsync(OrgFixture f)
    {
        var bm = await f.Db.Departments.FindAsync(f.BmId);
        bm!.BolognaProgramId = "bm-lisans";
        await f.Db.SaveChangesAsync();
        // Catalog: BIL301 (stays), plus 3301500 which Bologna no longer lists.
        f.Db.Courses.Add(new SelcukSDS.Api.Domain.Entities.Course { DepartmentId = f.BmId, CourseCode = "3301500", CourseName = "Eski Ders" });
        await f.Db.SaveChangesAsync();

        var client = new FakeBolognaClient
        {
            ListHtml = FakeBolognaClient.List(
                (3, "BIL301", "VERİ YAPILARI", "11", 5, true),
                (1, "3301151", "MATEMATİK-1", "12", 6, true))
        };
        client.Details["11"] = FakeBolognaClient.Detail(3, 1, "Ağaç yapılarını uygular", "Graf algoritmalarını uygular");
        client.Details["12"] = FakeBolognaClient.Detail(4, 0, "Limit bulur");
        return client;
    }

    [Fact]
    public async Task Start_requires_program_id_and_reports_unavailable_site()
    {
        var f = await OrgFixture.CreateAsync();
        var missing = await Service(f, new FakeBolognaClient()).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_PROGRAM_MISSING", missing.Code);
        Assert.Equal(ServiceErrorType.Validation, missing.ErrorType);

        (await f.Db.Departments.FindAsync(f.BmId))!.BolognaProgramId = "bm-lisans";
        await f.Db.SaveChangesAsync();
        var down = await Service(f, new FakeBolognaClient { ListUnavailable = true }).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_UNAVAILABLE", down.Code);
        Assert.Equal(ServiceErrorType.Upstream, down.ErrorType);

        var empty = await Service(f, new FakeBolognaClient { ListHtml = "<html>bakım</html>" }).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_PARSE_FAILED", empty.Code);
        Assert.Equal(ServiceErrorType.Upstream, empty.ErrorType);
        Assert.Empty(f.Db.BolognaImportBatches);
    }

    [Fact]
    public async Task Full_flow_creates_versions_moves_nothing_locked_and_blocks_second_apply()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);

        var started = await service.StartAsync(f.BmId, default);
        Assert.True(started.IsSuccess);
        Assert.Equal(3, started.Value!.TotalItems); // 2 listed + 1 removed

        var second = await service.StartAsync(f.BmId, default);
        Assert.Equal("IMPORT_IN_PROGRESS", second.Code);
        Assert.Equal(ServiceErrorType.Conflict, second.ErrorType);

        var progress = await service.FetchDetailsAsync(started.Value.Id, 1, default);
        Assert.Equal((1, 0, 1), (progress.Value!.Fetched, progress.Value.Failed, progress.Value.Remaining));
        progress = await service.FetchDetailsAsync(started.Value.Id, 10, default);
        Assert.Equal(ImportBatchStatus.Ready, progress.Value!.Status);

        var detail = (await service.GetAsync(started.Value.Id, default)).Value!;
        var bil301 = detail.Items.Single(i => i.Incoming.CourseCode == "BIL301");
        Assert.Equal(ImportChangeKind.Changed, bil301.ChangeKind); // semester/ects/hours/outcomes are new
        Assert.True(bil301.OutcomesChanged);
        Assert.Equal(ImportChangeKind.New, detail.Items.Single(i => i.Incoming.CourseCode == "3301151").ChangeKind);
        Assert.Equal(ImportChangeKind.Removed, detail.Items.Single(i => i.Incoming.CourseCode == "3301500").ChangeKind);

        var decided = await service.DecideAsync(started.Value.Id,
            detail.Items.Select(i => new ItemDecisionRequest { ItemId = i.Id, Decision = ImportDecision.Approved }).ToList(), default);
        Assert.True(decided.IsSuccess);

        var applied = await service.ApplyAsync(started.Value.Id, default);
        Assert.True(applied.IsSuccess);
        Assert.Equal((1, 1, 1), (applied.Value!.Created, applied.Value.Updated, applied.Value.Deactivated));

        var course = await f.Db.Courses.Include(c => c.OutcomeSets).ThenInclude(s => s.Outcomes).SingleAsync(c => c.CourseCode == "BIL301");
        Assert.Equal(3, course.Semester);
        Assert.Equal(CourseType.Compulsory, course.CourseType);
        Assert.Equal((3, 1), (course.TheoryHours, course.PracticeHours));
        Assert.Equal(["Ağaç yapılarını uygular", "Graf algoritmalarını uygular"],
            course.OutcomeSets.Single().Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Description));
        // Active/Closed/Archived offerings were not pinned to the new set (they had none and stay unchanged).
        Assert.Null((await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId))!.LearningOutcomeSetId);
        Assert.False((await f.Db.Courses.SingleAsync(c => c.CourseCode == "3301500")).IsActiveInCatalog);
        Assert.NotNull((await f.Db.Departments.FindAsync(f.BmId))!.BolognaSyncedAt);
        Assert.Equal(1, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.BolognaImportApplied));

        var again = await service.ApplyAsync(started.Value.Id, default);
        Assert.Equal("IMPORT_ALREADY_APPLIED", again.Code);
        Assert.Equal(ServiceErrorType.Conflict, again.ErrorType);
    }

    [Fact]
    public async Task Failed_detail_can_be_retried_and_empty_outcomes_never_overwrite_a_version()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        client.FailingDetails.Add("11");
        client.Details["12"] = "<html>çıktı tablosu yok</html>";
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var first = await service.FetchDetailsAsync(batchId, 10, default);
        Assert.Equal(1, first.Value!.Failed);
        Assert.Equal(ImportBatchStatus.Fetching, first.Value.Status);

        client.FailingDetails.Clear();
        var retry = await service.FetchDetailsAsync(batchId, 10, default);
        Assert.Equal(ImportBatchStatus.Ready, retry.Value!.Status);

        var math = (await service.GetAsync(batchId, default)).Value!.Items.Single(i => i.Incoming.CourseCode == "3301151");
        Assert.NotNull(math.Warning);
        Assert.Empty(math.IncomingOutcomes);
    }

    [Fact]
    public async Task Failed_details_can_be_skipped_and_the_rest_applies()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        client.FailingDetails.Add("11"); // BIL301 keeps failing
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var early = await service.SkipFailedAsync(batchId, default);
        Assert.Equal("IMPORT_DETAILS_PENDING", early.Code); // 3301151 not fetched yet
        Assert.Equal(ServiceErrorType.Conflict, early.ErrorType);

        var fetched = await service.FetchDetailsAsync(batchId, 20, default);
        Assert.Equal(ImportBatchStatus.Fetching, fetched.Value!.Status);

        var skipped = await service.SkipFailedAsync(batchId, default);
        Assert.Equal(1, skipped.Value);

        var detail = (await service.GetAsync(batchId, default)).Value!;
        Assert.Equal(ImportBatchStatus.Ready, detail.Summary.Status);
        var bil301 = detail.Items.Single(i => i.Incoming.CourseCode == "BIL301");
        Assert.True(bil301.IsBlocked);
        Assert.Equal(ImportDecision.Rejected, bil301.Decision);
        Assert.NotNull(bil301.Warning);

        var approveSkipped = await service.DecideAsync(batchId,
            [new ItemDecisionRequest { ItemId = bil301.Id, Decision = ImportDecision.Approved }], default);
        Assert.False(approveSkipped.IsSuccess);

        var math = detail.Items.Single(i => i.Incoming.CourseCode == "3301151");
        await service.DecideAsync(batchId, [new ItemDecisionRequest { ItemId = math.Id, Decision = ImportDecision.Approved }], default);
        var applied = await service.ApplyAsync(batchId, default);
        Assert.Equal(1, applied.Value!.Created);
        var untouched = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        Assert.Null(untouched.BolognaCourseId);

        var again = await service.SkipFailedAsync(batchId, default);
        Assert.Equal("IMPORT_ALREADY_APPLIED", again.Code);
    }

    [Fact]
    public async Task Pending_decisions_count_as_rejected()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal(3, applied.Value!.Rejected);
        Assert.True((await f.Db.Courses.SingleAsync(c => c.CourseCode == "3301500")).IsActiveInCatalog);
        Assert.False(await f.Db.Courses.AnyAsync(c => c.CourseCode == "3301151"));
    }

    [Fact]
    public async Task Unknown_incoming_hours_never_overwrite_catalog_hours()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var bil301 = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        bil301.TheoryHours = 2;
        bil301.PracticeHours = 2;
        await f.Db.SaveChangesAsync();
        client.Details["11"] = FakeBolognaClient.DetailNoHours("Ağaç yapılarını uygular");
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);

        var item = (await service.GetAsync(batchId, default)).Value!.Items.Single(i => i.Incoming.CourseCode == "BIL301");
        Assert.Null(item.Incoming.TheoryHours);
        await service.DecideAsync(batchId, [new ItemDecisionRequest { ItemId = item.Id, Decision = ImportDecision.Approved }], default);
        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal(1, applied.Value!.Updated);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        Assert.Equal(3, course.Semester);
        Assert.Equal((2, 2), (course.TheoryHours, course.PracticeHours));
    }

    [Fact]
    public async Task Decide_rejects_pending_or_unknown_decisions_without_changing_anything()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);
        var items = (await service.GetAsync(batchId, default)).Value!.Items;

        var pending = await service.DecideAsync(batchId,
        [
            new ItemDecisionRequest { ItemId = items[0].Id, Decision = ImportDecision.Approved },
            new ItemDecisionRequest { ItemId = items[1].Id, Decision = ImportDecision.Pending }
        ], default);
        Assert.Equal(ServiceErrorType.Validation, pending.ErrorType);

        var unknown = await service.DecideAsync(batchId,
            [new ItemDecisionRequest { ItemId = items[0].Id, Decision = (ImportDecision)42 }], default);
        Assert.Equal(ServiceErrorType.Validation, unknown.ErrorType);

        await f.Db.SaveChangesAsync();
        Assert.All(await f.Db.BolognaImportItems.AsNoTracking().Where(i => i.BatchId == batchId).ToListAsync(),
            i => Assert.Equal(ImportDecision.Pending, i.Decision));
    }

    [Fact]
    public async Task Decide_and_apply_on_a_fetching_batch_report_details_pending()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var decided = await service.DecideAsync(batchId, [], default);
        Assert.Equal("IMPORT_DETAILS_PENDING", decided.Code);
        var applied = await service.ApplyAsync(batchId, default);
        Assert.Equal("IMPORT_DETAILS_PENDING", applied.Code);
        Assert.Equal(ServiceErrorType.Conflict, applied.ErrorType);
    }

    [Fact]
    public async Task Stale_batch_on_apply_returns_conflict_instead_of_throwing()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);

        // Simulate another request having changed the batch since it was read.
        var batch = f.Db.BolognaImportBatches.Local.Single(b => b.Id == batchId);
        f.Db.Entry(batch).Property(b => b.ConcurrencyStamp).OriginalValue = Guid.NewGuid();

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal("IMPORT_ALREADY_APPLIED", applied.Code);
        Assert.Equal(ServiceErrorType.Conflict, applied.ErrorType);
    }

    [Fact]
    public async Task Stale_batch_on_discard_returns_conflict_instead_of_throwing()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var batch = f.Db.BolognaImportBatches.Local.Single(b => b.Id == batchId);
        f.Db.Entry(batch).Property(b => b.ConcurrencyStamp).OriginalValue = Guid.NewGuid();

        var discarded = await service.DiscardAsync(batchId, default);

        Assert.Equal("IMPORT_ALREADY_APPLIED", discarded.Code);
        Assert.Equal(ServiceErrorType.Conflict, discarded.ErrorType);
    }

    [Fact]
    public async Task Every_status_change_replaces_the_concurrency_stamp()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        Guid Stamp() => f.Db.BolognaImportBatches.AsNoTracking().Single(b => b.Id == batchId).ConcurrencyStamp;

        var fetching = Stamp();
        await service.FetchDetailsAsync(batchId, 20, default);
        var ready = Stamp();
        Assert.NotEqual(fetching, ready);
        await service.ApplyAsync(batchId, default);
        Assert.NotEqual(ready, Stamp());
    }

    [Fact]
    public async Task Stale_batch_on_apply_is_rejected_before_any_catalog_change()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);

        var batch = f.Db.BolognaImportBatches.Local.Single(b => b.Id == batchId);
        f.Db.Entry(batch).Property(b => b.ConcurrencyStamp).OriginalValue = Guid.NewGuid();

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal("IMPORT_ALREADY_APPLIED", applied.Code);
        await using var other = SecondContext(f);
        Assert.False(await other.Courses.AnyAsync(c => c.CourseCode == "3301151"));
    }

    [Fact]
    public async Task Outcome_version_clash_on_apply_returns_already_applied()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var batchId = await ReadyBatchAsync(f, Service(f, client));

        await using var other = SecondContext(f, new UniqueViolationOnAdd<LearningOutcomeSet>("IX_LearningOutcomeSets_CourseId_VersionNo"));
        var applied = await Service(other, client, f.HeadBmId).ApplyAsync(batchId, default);

        Assert.Equal("IMPORT_ALREADY_APPLIED", applied.Code);
        Assert.Equal(ServiceErrorType.Conflict, applied.ErrorType);
    }

    [Fact]
    public async Task Other_unique_violation_on_apply_returns_conflict_asking_for_restart()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var batchId = await ReadyBatchAsync(f, Service(f, client));

        await using var other = SecondContext(f, new UniqueViolationOnAdd<Course>("IX_Courses_DepartmentId_CourseCode"));
        var applied = await Service(other, client, f.HeadBmId).ApplyAsync(batchId, default);

        Assert.Equal(ServiceErrorType.Conflict, applied.ErrorType);
        Assert.NotEqual("IMPORT_ALREADY_APPLIED", applied.Code);
        Assert.Contains("yeniden başlatın", applied.Error);
    }

    [Fact]
    public async Task Open_batch_index_clash_on_start_returns_in_progress()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);

        await using var other = SecondContext(f, new UniqueViolationOnAdd<BolognaImportBatch>("UX_BolognaImportBatches_OpenPerDepartment"));
        var started = await Service(other, client, f.HeadBmId).StartAsync(f.BmId, default);

        Assert.Equal("IMPORT_IN_PROGRESS", started.Code);
        Assert.Equal(ServiceErrorType.Conflict, started.ErrorType);
    }

    [Fact]
    public async Task Missing_matched_course_on_apply_returns_conflict_and_changes_nothing()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var batchId = await ReadyBatchAsync(f, Service(f, client));
        await using (var other = SecondContext(f))
        {
            other.Courses.Remove(await other.Courses.SingleAsync(c => c.CourseCode == "3301500"));
            await other.SaveChangesAsync();
        }

        await using var fresh = SecondContext(f);
        var applied = await Service(fresh, client, f.HeadBmId).ApplyAsync(batchId, default);

        Assert.Equal(ServiceErrorType.Conflict, applied.ErrorType);
        Assert.Contains("Eşleşen ders bulunamadı", applied.Error);
        await using var check = SecondContext(f);
        Assert.Equal(ImportBatchStatus.Ready, (await check.BolognaImportBatches.SingleAsync(b => b.Id == batchId)).Status);
        Assert.False(await check.Courses.AnyAsync(c => c.CourseCode == "3301151"));
    }

    [Fact]
    public async Task Blocked_item_is_never_applied_even_if_marked_approved()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);
        var math = await f.Db.BolognaImportItems.SingleAsync(i => i.BatchId == batchId && i.CourseCode == "3301151");
        math.IsBlocked = true; // e.g. written by an older version; Decide would refuse this
        await f.Db.SaveChangesAsync();

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal((0, 1), (applied.Value!.Created, applied.Value.Rejected));
        Assert.False(await f.Db.Courses.AnyAsync(c => c.CourseCode == "3301151"));
    }

    [Fact]
    public async Task Decide_replaces_the_stamp_and_reports_a_stale_batch_as_conflict()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service, ImportDecision.Pending);
        var item = (await service.GetAsync(batchId, default)).Value!.Items[0];
        var batch = f.Db.BolognaImportBatches.Local.Single(b => b.Id == batchId);
        var before = batch.ConcurrencyStamp;

        await service.DecideAsync(batchId, [new ItemDecisionRequest { ItemId = item.Id, Decision = ImportDecision.Rejected }], default);
        Assert.NotEqual(before, batch.ConcurrencyStamp);

        f.Db.Entry(batch).Property(b => b.ConcurrencyStamp).OriginalValue = Guid.NewGuid();
        var stale = await service.DecideAsync(batchId, [new ItemDecisionRequest { ItemId = item.Id, Decision = ImportDecision.Approved }], default);
        Assert.Equal("IMPORT_ALREADY_APPLIED", stale.Code);
        Assert.Equal(ServiceErrorType.Conflict, stale.ErrorType);
    }

    [Fact]
    public async Task Decide_rejects_approving_a_duplicate_code_row()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        client.ListHtml = FakeBolognaClient.List(
            (3, "BIL301", "VERİ YAPILARI", "11", 5, true),
            (4, "BIL301", "VERİ YAPILARI II", "13", 5, true),
            (1, "3301151", "MATEMATİK-1", "12", 6, true));
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service, ImportDecision.Pending);
        var duplicate = (await service.GetAsync(batchId, default)).Value!.Items.First(i => i.Incoming.CourseCode == "BIL301");
        Assert.True(duplicate.IsBlocked);

        var decided = await service.DecideAsync(batchId,
            [new ItemDecisionRequest { ItemId = duplicate.Id, Decision = ImportDecision.Approved }], default);

        Assert.Equal(ServiceErrorType.Validation, decided.ErrorType);
    }

    [Fact]
    public async Task Apply_moves_draft_offerings_to_the_new_version()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var bil301 = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var draft = new AcademicTerm
        {
            FacultyId = f.FacultyId, AcademicYear = "2027-2028", Season = TermSeason.Fall, Status = TermStatus.Draft,
            StartDate = new DateOnly(2027, 9, 1), EndDate = new DateOnly(2028, 1, 31)
        };
        f.Db.AcademicTerms.Add(draft);
        await f.Db.SaveChangesAsync();
        var offering = new CourseOffering { CourseId = bil301.Id, TermId = draft.Id };
        f.Db.CourseOfferings.Add(offering);
        await f.Db.SaveChangesAsync();
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal(1, applied.Value!.DraftOfferingsMoved);
        var set = await f.Db.LearningOutcomeSets.SingleAsync(s => s.CourseId == bil301.Id);
        Assert.Equal(set.Id, (await f.Db.CourseOfferings.FindAsync(offering.Id))!.LearningOutcomeSetId);
        Assert.Null((await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId))!.LearningOutcomeSetId);
    }

    [Fact]
    public async Task Inactive_course_listed_again_is_reactivated_on_apply()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        (await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).IsActiveInCatalog = false;
        await f.Db.SaveChangesAsync();
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);

        await service.ApplyAsync(batchId, default);

        Assert.True((await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301")).IsActiveInCatalog);
    }

    [Fact]
    public async Task Approved_change_without_outcomes_keeps_the_existing_version()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var bil301 = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        f.Db.LearningOutcomeSets.Add(new LearningOutcomeSet
        {
            CourseId = bil301.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes = [new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Eski çıktı" }]
        });
        await f.Db.SaveChangesAsync();
        client.Details["11"] = FakeBolognaClient.Detail(3, 1); // hours known, no outcomes
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal(1, applied.Value!.Updated);
        var sets = await f.Db.LearningOutcomeSets.Include(s => s.Outcomes).Where(s => s.CourseId == bil301.Id).ToListAsync();
        Assert.Equal("Eski çıktı", Assert.Single(Assert.Single(sets).Outcomes).Description);
        Assert.Equal(3, (await f.Db.Courses.SingleAsync(c => c.Id == bil301.Id)).Semester);
    }

    [Fact]
    public async Task Unchanged_row_is_left_untouched_on_apply()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var math = new Course
        {
            DepartmentId = f.BmId, CourseCode = "3301151", CourseName = "MATEMATİK-1", Semester = 1, Ects = 6,
            CourseType = CourseType.Compulsory, TheoryHours = 4, PracticeHours = 0
        };
        f.Db.Courses.Add(math);
        await f.Db.SaveChangesAsync();
        f.Db.LearningOutcomeSets.Add(new LearningOutcomeSet
        {
            CourseId = math.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes = [new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Limit bulur" }]
        });
        await f.Db.SaveChangesAsync();
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);
        Assert.Equal(ImportChangeKind.Unchanged,
            (await service.GetAsync(batchId, default)).Value!.Items.Single(i => i.Incoming.CourseCode == "3301151").ChangeKind);

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal((0, 1), (applied.Value!.Created, applied.Value.Updated)); // only BIL301
        Assert.Null((await f.Db.Courses.SingleAsync(c => c.Id == math.Id)).BolognaCourseId);
        Assert.Equal(1, await f.Db.LearningOutcomeSets.CountAsync(s => s.CourseId == math.Id));
        Assert.False(await f.Db.AuditLogs.AnyAsync(a => a.Action == AuditActions.CatalogCourseUpdated && a.EntityId == math.Id.ToString()));
    }

    [Fact]
    public async Task Changed_audit_old_values_include_the_course_code()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = await ReadyBatchAsync(f, service);

        await service.ApplyAsync(batchId, default);

        var bil301 = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var log = await f.Db.AuditLogs.SingleAsync(a => a.Action == AuditActions.CatalogCourseUpdated && a.EntityId == bil301.Id.ToString());
        Assert.Contains("BIL301", log.OldValuesJson);
    }
}
