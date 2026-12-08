using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Bologna;

public interface IBolognaImportService
{
    Task<ServiceResult<BolognaImportSummaryDto>> StartAsync(int departmentId, CancellationToken ct);
    Task<ServiceResult<FetchDetailsResultDto>> FetchDetailsAsync(int batchId, int take, CancellationToken ct);
    Task<ServiceResult<BolognaImportDetailDto>> GetAsync(int batchId, CancellationToken ct);
    Task<BolognaImportSummaryDto?> GetCurrentAsync(int departmentId, CancellationToken ct);
    Task<ServiceResult<int>> DecideAsync(int batchId, IReadOnlyList<ItemDecisionRequest> decisions, CancellationToken ct);
    Task<ServiceResult<ApplyImportResultDto>> ApplyAsync(int batchId, CancellationToken ct);
    Task<ServiceResult<int>> DiscardAsync(int batchId, CancellationToken ct);
    Task<ServiceResult<int>> SkipFailedAsync(int batchId, CancellationToken ct);
}

public sealed class BolognaImportService(
    AppDbContext db,
    IBolognaClient client,
    IAuditLogger audit,
    ICurrentUser currentUser,
    IOutcomeSetService outcomeSets) : IBolognaImportService
{
    private const int MaxParallelRequests = 4;
    private const string NoOutcomesWarning = "Bologna'da bu ders için öğrenme çıktısı yok; mevcut çıktılar korunur.";
    private const string AlreadyAppliedMessage = "Bu aktarım başka bir kullanıcı tarafından uygulandı.";
    private const string StaleBatchMessage = "Bu aktarım başka bir kullanıcı tarafından değiştirildi; sayfayı yenileyin.";

    public async Task<ServiceResult<BolognaImportSummaryDto>> StartAsync(int departmentId, CancellationToken ct)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        if (department is null)
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.NotFound, "Bölüm bulunamadı.");
        if (string.IsNullOrWhiteSpace(department.BolognaProgramId))
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Validation, "Bölümün Bologna program kimliği tanımlı değil.", ErrorCodes.BolognaProgramMissing);

        var open = await OpenBatchQuery(departmentId).Select(b => b.Id).FirstOrDefaultAsync(ct);
        if (open != 0)
            return InProgress<BolognaImportSummaryDto>($"Bu bölüm için süren bir aktarım var (#{open}).");

        string html;
        try
        {
            html = await client.GetCourseListHtmlAsync(department.BolognaProgramId, ct);
        }
        catch (BolognaUnavailableException)
        {
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Upstream, "Bologna sitesine şu an ulaşılamıyor, mevcut veriler değişmedi.", ErrorCodes.BolognaUnavailable);
        }

        IReadOnlyList<BolognaListedCourse> listed;
        try
        {
            listed = BolognaHtmlParser.ParseCourseList(html);
        }
        catch (RegexMatchTimeoutException)
        {
            listed = [];
        }

        if (listed.Count == 0)
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Upstream, "Bologna ders listesi okunamadı; site yapısı değişmiş olabilir.", ErrorCodes.BolognaParseFailed);

        var catalog = await db.Courses.AsNoTracking()
            .Where(c => c.DepartmentId == departmentId)
            .Select(c => new CatalogSnapshot(c.Id, c.CourseCode, c.CourseName, c.Semester, c.Ects, c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog))
            .ToListAsync(ct);
        var match = BolognaDiff.MatchList(listed, catalog);

        var batch = new BolognaImportBatch
        {
            DepartmentId = departmentId,
            ProgramId = department.BolognaProgramId,
            StartedById = currentUser.RequireUserId(),
            StartedAt = DateTime.UtcNow,
            Status = ImportBatchStatus.Fetching,
            ConcurrencyStamp = Guid.NewGuid()
        };
        foreach (var item in match.Items)
        {
            batch.Items.Add(new BolognaImportItem
            {
                CourseCode = item.Listed.Code,
                CourseName = item.Listed.Name,
                Semester = item.Listed.Semester,
                Ects = item.Listed.Ects,
                CourseType = item.Listed.CourseType,
                BolognaCourseId = item.Listed.BolognaCourseId,
                MatchedCourseId = item.Match?.CourseId,
                ChangeKind = item.Kind,
                IsBlocked = item.IsBlocked,
                Warning = item.Warning,
                DetailStatus = item.IsBlocked ? ImportDetailStatus.NotApplicable : ImportDetailStatus.Pending
            });
        }
        foreach (var removed in match.Removed)
        {
            batch.Items.Add(new BolognaImportItem
            {
                CourseCode = removed.CourseCode,
                CourseName = removed.CourseName,
                Semester = removed.Semester,
                Ects = removed.Ects,
                CourseType = removed.CourseType,
                MatchedCourseId = removed.CourseId,
                ChangeKind = ImportChangeKind.Removed,
                DetailStatus = ImportDetailStatus.NotApplicable
            });
        }

        if (batch.Items.All(i => i.DetailStatus != ImportDetailStatus.Pending)) batch.Status = ImportBatchStatus.Ready;
        db.BolognaImportBatches.Add(batch);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.UniqueConstraintName() is string constraint
            && constraint == db.UniqueIndexName<BolognaImportBatch>(nameof(BolognaImportBatch.DepartmentId)))
        {
            // A concurrent start won the race for the "one open batch per department" index.
            return InProgress<BolognaImportSummaryDto>("Bu bölüm için süren bir aktarım var.");
        }

        return ServiceResult<BolognaImportSummaryDto>.Ok(await SummaryAsync(batch.Id, ct));
    }

    public async Task<ServiceResult<FetchDetailsResultDto>> FetchDetailsAsync(int batchId, int take, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<FetchDetailsResultDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Fetching && batch.Status != ImportBatchStatus.Ready)
            return Fail<FetchDetailsResultDto>(ServiceErrorType.Conflict, "Aktarım kapanmış.", ErrorCodes.ImportAlreadyApplied);

        take = Math.Clamp(take, 1, 20);
        var items = await db.BolognaImportItems
            .Where(i => i.BatchId == batchId && (i.DetailStatus == ImportDetailStatus.Pending || i.DetailStatus == ImportDetailStatus.Failed))
            .OrderBy(i => i.DetailStatus).ThenBy(i => i.Id)
            .Take(take)
            .ToListAsync(ct);

        // HTTP in parallel (max 4); DbContext work stays sequential.
        using var gate = new SemaphoreSlim(MaxParallelRequests);
        var fetches = items.Select(async item =>
        {
            await gate.WaitAsync(ct);
            try { return (item, html: await client.GetCourseDetailHtmlAsync(batch.ProgramId, item.BolognaCourseId!, ct), error: (string?)null); }
            catch (BolognaUnavailableException ex) { return (item, html: (string?)null, error: ex.Message); }
            finally { gate.Release(); }
        }).ToList();
        var results = await Task.WhenAll(fetches);

        var matchedIds = items.Where(i => i.MatchedCourseId is not null).Select(i => i.MatchedCourseId!.Value).ToList();
        var snapshots = await db.Courses.AsNoTracking().Where(c => matchedIds.Contains(c.Id))
            .Select(c => new CatalogSnapshot(c.Id, c.CourseCode, c.CourseName, c.Semester, c.Ects, c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog))
            .ToDictionaryAsync(c => c.CourseId, ct);
        var currentOutcomes = await LatestOutcomesAsync(matchedIds, ct);

        int fetched = 0, failed = 0;
        foreach (var (item, html, error) in results)
        {
            BolognaCourseDetail? detail = null;
            var fetchError = error;
            if (html is not null)
            {
                try { detail = BolognaHtmlParser.ParseCourseDetail(html); }
                catch (RegexMatchTimeoutException) { fetchError = "Ayrıntı sayfası okunamadı."; }
            }

            if (detail is null)
            {
                item.DetailStatus = ImportDetailStatus.Failed;
                item.Error = fetchError;
                failed++;
                continue;
            }

            item.TheoryHours = detail.TheoryHours;
            item.PracticeHours = detail.PracticeHours;
            item.OutcomesJson = JsonSerializer.Serialize(detail.Outcomes);
            item.DetailStatus = ImportDetailStatus.Fetched;
            item.Error = null;
            item.Warning = detail.Outcomes.Count == 0 ? NoOutcomesWarning : null;

            var snapshot = item.MatchedCourseId is int id ? snapshots.GetValueOrDefault(id) : null;
            var existing = item.MatchedCourseId is int cid ? currentOutcomes.GetValueOrDefault(cid) ?? [] : [];
            item.OutcomesChanged = detail.Outcomes.Count > 0 && !BolognaDiff.SameOutcomes(existing, detail.Outcomes);
            var listed = new BolognaListedCourse(item.CourseCode, item.CourseName, item.Semester, item.Ects, item.CourseType, item.BolognaCourseId ?? string.Empty);
            item.ChangeKind = BolognaDiff.Classify(listed, snapshot, detail.TheoryHours, detail.PracticeHours, item.OutcomesChanged);
            fetched++;
        }

        await db.SaveChangesAsync(ct);
        var remaining = await db.BolognaImportItems.CountAsync(i => i.BatchId == batchId &&
            (i.DetailStatus == ImportDetailStatus.Pending || i.DetailStatus == ImportDetailStatus.Failed), ct);
        if (remaining == 0 && batch.Status == ImportBatchStatus.Fetching)
        {
            batch.Status = ImportBatchStatus.Ready;
            batch.ConcurrencyStamp = Guid.NewGuid();
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale<FetchDetailsResultDto>();
            }
        }

        return ServiceResult<FetchDetailsResultDto>.Ok(new FetchDetailsResultDto(fetched, failed, remaining, batch.Status));
    }

    public async Task<ServiceResult<BolognaImportDetailDto>> GetAsync(int batchId, CancellationToken ct)
    {
        if (!await db.BolognaImportBatches.AnyAsync(b => b.Id == batchId, ct))
            return Fail<BolognaImportDetailDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");

        var items = await db.BolognaImportItems.AsNoTracking().Where(i => i.BatchId == batchId).OrderBy(i => i.Semester).ThenBy(i => i.CourseCode).ToListAsync(ct);
        var matchedIds = items.Where(i => i.MatchedCourseId is not null).Select(i => i.MatchedCourseId!.Value).ToList();
        var courses = await db.Courses.AsNoTracking().Where(c => matchedIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var outcomes = await LatestOutcomesAsync(matchedIds, ct);
        var versions = await db.LearningOutcomeSets.AsNoTracking().Where(s => matchedIds.Contains(s.CourseId))
            .GroupBy(s => s.CourseId).Select(g => new { g.Key, Max = g.Max(s => s.VersionNo) }).ToDictionaryAsync(x => x.Key, x => x.Max, ct);

        var dtos = items.Select(i =>
        {
            var course = i.MatchedCourseId is int id ? courses.GetValueOrDefault(id) : null;
            return new BolognaImportItemDto(
                i.Id, i.ChangeKind, i.DetailStatus, i.Decision, i.IsBlocked, i.OutcomesChanged, i.Error, i.Warning, i.MatchedCourseId,
                course is null ? null : new CourseFieldsDto(course.CourseCode, course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog),
                new CourseFieldsDto(i.CourseCode, i.CourseName, i.Semester, i.Ects, i.CourseType, i.TheoryHours, i.PracticeHours, i.ChangeKind != ImportChangeKind.Removed),
                course is null ? [] : outcomes.GetValueOrDefault(course.Id) ?? [],
                JsonSerializer.Deserialize<List<string>>(i.OutcomesJson) ?? [],
                course is null ? null : versions.TryGetValue(course.Id, out var v) ? v : null);
        }).ToList();

        return ServiceResult<BolognaImportDetailDto>.Ok(new BolognaImportDetailDto(await SummaryAsync(batchId, ct), dtos));
    }

    public async Task<BolognaImportSummaryDto?> GetCurrentAsync(int departmentId, CancellationToken ct)
    {
        var id = await OpenBatchQuery(departmentId).Select(b => b.Id).FirstOrDefaultAsync(ct);
        return id == 0 ? null : await SummaryAsync(id, ct);
    }

    public async Task<ServiceResult<int>> DecideAsync(int batchId, IReadOnlyList<ItemDecisionRequest> decisions, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Ready)
            return NotReady<int>(batch, "Karar yalnızca hazır aktarımda verilebilir.");

        var ids = decisions.Select(d => d.ItemId).ToList();
        var items = await db.BolognaImportItems.Where(i => i.BatchId == batchId && ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        // Validate everything first so a rejected request never leaves half-applied decisions behind.
        foreach (var decision in decisions)
        {
            if (decision.Decision is not (ImportDecision.Approved or ImportDecision.Rejected))
                return Fail<int>(ServiceErrorType.Validation, "Karar yalnızca onay ya da ret olabilir.");
            if (!items.TryGetValue(decision.ItemId, out var item))
                return Fail<int>(ServiceErrorType.Validation, $"#{decision.ItemId} bu aktarıma ait değil.");
            if (decision.Decision == ImportDecision.Approved && item.IsBlocked)
                return Fail<int>(ServiceErrorType.Validation, $"{item.CourseCode} engellenmiş bir satır olduğu için onaylanamaz.");
        }

        foreach (var decision in decisions)
        {
            items[decision.ItemId].Decision = decision.Decision;
        }

        // Touch the stamp so a decision racing an apply (or another decision) is rejected instead of lost.
        batch.ConcurrencyStamp = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale<int>();
        }

        return ServiceResult<int>.Ok(decisions.Count);
    }

    public async Task<ServiceResult<ApplyImportResultDto>> ApplyAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<ApplyImportResultDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Ready)
            return NotReady<ApplyImportResultDto>(batch, "Bu aktarım zaten uygulanmış ya da kapatılmış.");

        // Catalog courses touched by approved Changed/Removed rows, loaded once. Courses are never deleted,
        // so a missing one means the catalog no longer matches this batch.
        var matchedIds = batch.Items
            .Where(i => IsApplicable(i) && i.ChangeKind is ImportChangeKind.Changed or ImportChangeKind.Removed)
            .Select(i => i.MatchedCourseId)
            .ToList();
        var ids = matchedIds.OfType<int>().ToList();
        var courses = await db.Courses.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        if (matchedIds.Any(id => id is null || !courses.ContainsKey(id.Value)))
            return Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, "Eşleşen ders bulunamadı; aktarımı yeniden başlatın.");

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        int created = 0, updated = 0, deactivated = 0, rejected = 0, setsCreated = 0, moved = 0;

        try
        {
            // Claim the batch first: a concurrent apply fails here (stale stamp) before touching the catalog.
            // On a relational provider the claim rolls back with the transaction if anything later fails.
            batch.Status = ImportBatchStatus.Applied;
            batch.AppliedAt = DateTime.UtcNow;
            batch.AppliedById = currentUser.RequireUserId();
            batch.ConcurrencyStamp = Guid.NewGuid();
            await db.SaveChangesAsync(ct);

            foreach (var item in batch.Items)
            {
                if (!IsApplicable(item))
                {
                    if (item.Decision != ImportDecision.Approved || item.IsBlocked) { item.Decision = ImportDecision.Rejected; rejected++; }
                    continue;
                }

                var outcomes = JsonSerializer.Deserialize<List<string>>(item.OutcomesJson) ?? [];
                switch (item.ChangeKind)
                {
                    case ImportChangeKind.New:
                    {
                        var course = new Course { DepartmentId = batch.DepartmentId };
                        CopyFields(item, course);
                        db.Courses.Add(course);
                        await db.SaveChangesAsync(ct);
                        audit.Record(AuditActions.CatalogCourseCreated, nameof(Course), course.Id,
                            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Ects, Source = "Bologna" }, departmentId: course.DepartmentId);
                        created++;
                        if (outcomes.Count > 0)
                        {
                            await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Bologna, outcomes.Select(o => new NewOutcome(null, o)).ToList(), null, batch.Id, ct);
                            setsCreated++;
                        }
                        break;
                    }
                    case ImportChangeKind.Changed:
                    {
                        var course = courses[item.MatchedCourseId!.Value];
                        var old = new { course.CourseCode, course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog };
                        CopyFields(item, course);
                        audit.Record(AuditActions.CatalogCourseUpdated, nameof(Course), course.Id, oldValues: old,
                            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog },
                            departmentId: course.DepartmentId);
                        updated++;
                        if (item.OutcomesChanged && outcomes.Count > 0)
                        {
                            var before = await db.CourseOfferings.CountAsync(o => o.CourseId == course.Id && o.Term.Status == TermStatus.Draft, ct);
                            await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Bologna, outcomes.Select(o => new NewOutcome(null, o)).ToList(), null, batch.Id, ct);
                            setsCreated++;
                            moved += before;
                        }
                        break;
                    }
                    case ImportChangeKind.Removed:
                    {
                        var course = courses[item.MatchedCourseId!.Value];
                        course.IsActiveInCatalog = false;
                        audit.Record(AuditActions.CatalogCourseDeactivated, nameof(Course), course.Id,
                            oldValues: new { IsActiveInCatalog = true }, newValues: new { IsActiveInCatalog = false }, departmentId: course.DepartmentId);
                        deactivated++;
                        break;
                    }
                }
            }

            var department = await db.Departments.FirstAsync(d => d.Id == batch.DepartmentId, ct);
            department.BolognaSyncedAt = batch.AppliedAt;
            var result = new ApplyImportResultDto(created, updated, deactivated, rejected, setsCreated, moved);
            audit.Record(AuditActions.BolognaImportApplied, nameof(BolognaImportBatch), batch.Id, newValues: result, departmentId: batch.DepartmentId);

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return ServiceResult<ApplyImportResultDto>.Ok(result);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, AlreadyAppliedMessage, ErrorCodes.ImportAlreadyApplied);
        }
        catch (DbUpdateException ex) when (ex.UniqueConstraintName() is string constraint)
        {
            // The transaction rolls back on dispose.
            return constraint == db.UniqueIndexName<LearningOutcomeSet>(nameof(LearningOutcomeSet.CourseId), nameof(LearningOutcomeSet.VersionNo))
                ? Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, AlreadyAppliedMessage, ErrorCodes.ImportAlreadyApplied)
                : Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, "Katalog bu sırada değişti (ör. aynı kodlu bir ders eklendi); aktarımı yeniden başlatın.");
        }
    }

    public async Task<ServiceResult<int>> DiscardAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status is ImportBatchStatus.Applied or ImportBatchStatus.Discarded)
            return Fail<int>(ServiceErrorType.Conflict, "Bu aktarım zaten kapatılmış.", ErrorCodes.ImportAlreadyApplied);
        batch.Status = ImportBatchStatus.Discarded;
        batch.ConcurrencyStamp = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale<int>();
        }

        return ServiceResult<int>.Ok(batch.Id);
    }

    /// <summary>
    /// Excludes rows whose detail page could not be fetched so the batch can become Ready (user decision).
    /// The excluded courses are left untouched; the next import picks them up again.
    /// </summary>
    public async Task<ServiceResult<int>> SkipFailedAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Fetching)
            return Fail<int>(ServiceErrorType.Conflict, "Aktarım ayrıntı getirme aşamasında değil.", ErrorCodes.ImportAlreadyApplied);
        if (batch.Items.Any(i => i.DetailStatus == ImportDetailStatus.Pending))
            return Fail<int>(ServiceErrorType.Conflict, "Henüz getirilmemiş dersler var; önce getirmeyi tamamlayın.", ErrorCodes.ImportDetailsPending);

        var failed = batch.Items.Where(i => i.DetailStatus == ImportDetailStatus.Failed).ToList();
        foreach (var item in failed)
        {
            item.Warning = $"Ayrıntı alınamadı ({item.Error}); bu aktarımda dışarıda bırakıldı.";
            item.Error = null;
            item.DetailStatus = ImportDetailStatus.NotApplicable;
            item.IsBlocked = true;
            item.Decision = ImportDecision.Rejected;
        }

        batch.Status = ImportBatchStatus.Ready;
        batch.ConcurrencyStamp = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale<int>();
        }

        return ServiceResult<int>.Ok(failed.Count);
    }

    private static void CopyFields(BolognaImportItem item, Course course)
    {
        course.CourseCode = item.CourseCode;
        course.CourseName = item.CourseName;
        course.Semester = item.Semester;
        course.Ects = item.Ects;
        course.CourseType = item.CourseType;
        // Null hours mean "unknown" (no hours on the detail page); keep what the catalog already has.
        if (item.TheoryHours is not null) course.TheoryHours = item.TheoryHours;
        if (item.PracticeHours is not null) course.PracticeHours = item.PracticeHours;
        course.BolognaCourseId = item.BolognaCourseId;
        course.IsActiveInCatalog = true;
    }

    /// <summary>Applicable = approved, not blocked and something to change.</summary>
    private static bool IsApplicable(BolognaImportItem item) =>
        item.Decision == ImportDecision.Approved && !item.IsBlocked && item.ChangeKind != ImportChangeKind.Unchanged;

    private IQueryable<BolognaImportBatch> OpenBatchQuery(int departmentId) =>
        db.BolognaImportBatches.Where(b => b.DepartmentId == departmentId &&
            (b.Status == ImportBatchStatus.Fetching || b.Status == ImportBatchStatus.Ready));

    private async Task<Dictionary<int, IReadOnlyList<string>>> LatestOutcomesAsync(IReadOnlyCollection<int> courseIds, CancellationToken ct)
    {
        var sets = await db.LearningOutcomeSets.AsNoTracking()
            .Where(s => courseIds.Contains(s.CourseId))
            .Select(s => new { s.CourseId, s.VersionNo, Outcomes = s.Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Description).ToList() })
            .ToListAsync(ct);
        return sets.GroupBy(s => s.CourseId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.OrderByDescending(s => s.VersionNo).First().Outcomes);
    }

    private async Task<BolognaImportSummaryDto> SummaryAsync(int batchId, CancellationToken ct) =>
        await db.BolognaImportBatches.AsNoTracking().Where(b => b.Id == batchId)
            .Select(b => new BolognaImportSummaryDto(
                b.Id, b.DepartmentId, b.Status, b.StartedAt,
                db.Users.Where(u => u.Id == b.StartedById).Select(u => u.FullName).FirstOrDefault() ?? string.Empty,
                b.Items.Count,
                b.Items.Count(i => i.DetailStatus == ImportDetailStatus.Pending),
                b.Items.Count(i => i.DetailStatus == ImportDetailStatus.Failed)))
            .FirstAsync(ct);

    /// <summary>A Fetching batch is "not ready yet"; any other non-Ready status is closed.</summary>
    private static ServiceResult<T> NotReady<T>(BolognaImportBatch batch, string closedMessage) =>
        batch.Status == ImportBatchStatus.Fetching
            ? Fail<T>(ServiceErrorType.Conflict, "Ders ayrıntıları henüz tamamlanmadı.", ErrorCodes.ImportDetailsPending)
            : Fail<T>(ServiceErrorType.Conflict, closedMessage, ErrorCodes.ImportAlreadyApplied);

    private static ServiceResult<T> InProgress<T>(string message) =>
        Fail<T>(ServiceErrorType.Conflict, message, ErrorCodes.ImportInProgress);

    private static ServiceResult<T> Stale<T>() =>
        Fail<T>(ServiceErrorType.Conflict, StaleBatchMessage, ErrorCodes.ImportAlreadyApplied);

    private static ServiceResult<T> Fail<T>(ServiceErrorType type, string message, string? code = null) =>
        ServiceResult<T>.Fail(type, message, code);
}
