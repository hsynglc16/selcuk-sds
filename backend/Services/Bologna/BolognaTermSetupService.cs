using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>Shared rule for a new offering: it is pinned to the course's newest outcome set (if any).</summary>
public static class OfferingDefaults
{
    public static Task<int?> LatestOutcomeSetIdAsync(AppDbContext db, int courseId, CancellationToken ct) =>
        db.LearningOutcomeSets.Where(s => s.CourseId == courseId)
            .OrderByDescending(s => s.VersionNo).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct);
}

public interface IBolognaTermSetupService
{
    /// <summary>One list-page fetch: the term's courses (season parity) with coordinator and catalog/offering state.</summary>
    Task<ServiceResult<TermSetupPreviewDto>> PreviewAsync(int departmentId, AcademicTerm term, CancellationToken ct);

    /// <summary>Upserts catalog + outcomes, opens the offerings and assigns the responsible for the given courses.</summary>
    Task<ServiceResult<TermSetupResultDto>> SetupAsync(int departmentId, AcademicTerm term, IReadOnlyList<string> bolognaCourseIds, CancellationToken ct);
}

public sealed class BolognaTermSetupService(
    AppDbContext db,
    IBolognaClient client,
    IAuditLogger audit,
    ICurrentUser currentUser,
    IOutcomeSetService outcomeSets,
    IPasswordHasher hasher,
    IStaffDirectory staffDirectory,
    ILogger<BolognaTermSetupService> logger) : IBolognaTermSetupService
{
    private const int MaxParallelRequests = 4;
    private const string EmailDomain = "selcuk.edu.tr";
    private const string OutcomeSetNote = "Dönem başlatma (Bologna)";

    private sealed record UserRef(int Id, string FullName);

    public async Task<ServiceResult<TermSetupPreviewDto>> PreviewAsync(int departmentId, AcademicTerm term, CancellationToken ct)
    {
        var listed = await LoadListAsync(departmentId, term, ct);
        if (!listed.IsSuccess) return Fail<TermSetupPreviewDto>(listed);
        var (_, courses) = listed.Value;

        var catalog = await CatalogByCodeAsync(departmentId, ct);
        var offeredCourseIds = await OfferedCourseIdsAsync(departmentId, term.Id, ct);
        var users = await ActiveUsersByKeyAsync(ct);

        var dtos = courses
            .Where(c => InstructorNames.MatchesSeason(c.Semester, term.Season))
            .OrderBy(c => c.Semester ?? int.MaxValue).ThenBy(c => c.CourseType == CourseType.Elective).ThenBy(c => c.Code)
            .Select(c =>
            {
                var instructor = InstructorNames.Parse(c.CoordinatorName);
                var matched = instructor is null ? null : users.GetValueOrDefault(instructor.FullName.ToUpper(TrCulture));
                var course = catalog.GetValueOrDefault(BolognaDiff.NormalizeCode(c.Code));
                return new TermSetupCourseDto(
                    c.BolognaCourseId, c.Code, c.Name, c.Semester, InstructorNames.ClassYear(c.Semester), c.Ects, c.CourseType,
                    c.CoordinatorName, instructor?.FullName, matched?.Id, matched?.FullName,
                    course is not null, course is not null && offeredCourseIds.Contains(course.Id));
            })
            .ToList();

        return ServiceResult<TermSetupPreviewDto>.Ok(new TermSetupPreviewDto(
            new TermSetupTermDto(term.Id, term.AcademicYear, term.Season, term.Status, TermLabels.Format(term.AcademicYear, term.Season)),
            dtos));
    }

    public async Task<ServiceResult<TermSetupResultDto>> SetupAsync(
        int departmentId, AcademicTerm term, IReadOnlyList<string> bolognaCourseIds, CancellationToken ct)
    {
        var requested = bolognaCourseIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct().ToList();
        if (requested.Count == 0 || requested.Count > TermSetupRequest.MaxCoursesPerRequest)
            return ServiceResult<TermSetupResultDto>.Fail(ServiceErrorType.Validation,
                $"Bir istekte 1 ile {TermSetupRequest.MaxCoursesPerRequest} arasında ders gönderilmelidir.");

        var listed = await LoadListAsync(departmentId, term, ct);
        if (!listed.IsSuccess) return Fail<TermSetupResultDto>(listed);
        var (programId, courses) = listed.Value;
        var byId = courses.GroupBy(c => c.BolognaCourseId).ToDictionary(g => g.Key, g => g.First());

        var catalog = await CatalogByCodeAsync(departmentId, ct);
        var offeredCourseIds = await OfferedCourseIdsAsync(departmentId, term.Id, ct);

        // Courses already opened this term are left alone: no detail fetch, no user creation.
        var toFetch = requested
            .Where(id => byId.TryGetValue(id, out var c) &&
                         !(catalog.GetValueOrDefault(BolognaDiff.NormalizeCode(c.Code)) is { } existing && offeredCourseIds.Contains(existing.Id)))
            .ToList();
        var details = await FetchDetailsAsync(programId, toFetch, ct);

        var users = await ActiveUsersByKeyAsync(ct);
        var actorId = currentUser.RequireUserId();
        var results = new List<TermSetupResultItemDto>();
        IReadOnlyDictionary<string, StaffDirectoryEntry>? directory = null;

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        try
        {
            foreach (var id in requested)
            {
                if (!byId.TryGetValue(id, out var listedCourse))
                {
                    results.Add(new TermSetupResultItemDto(id, null, TermSetupStatus.Failed, null, null, false,
                        "Ders Bologna listesinde bulunamadı.", null));
                    continue;
                }

                var code = BolognaDiff.NormalizeCode(listedCourse.Code);
                var course = catalog.GetValueOrDefault(code);
                if (course is not null && offeredCourseIds.Contains(course.Id))
                {
                    var offeringId = await db.CourseOfferings.Where(o => o.CourseId == course.Id && o.TermId == term.Id)
                        .Select(o => o.Id).FirstAsync(ct);
                    results.Add(new TermSetupResultItemDto(id, code, TermSetupStatus.AlreadyOffered, offeringId, null, false, null, null));
                    continue;
                }

                var (detail, detailError) = details.GetValueOrDefault(id);
                course = await UpsertCourseAsync(departmentId, course, listedCourse with { Code = code }, detail, ct);
                catalog[code] = course;

                if (detail is null)
                {
                    results.Add(new TermSetupResultItemDto(id, code, TermSetupStatus.Failed, null, null, false,
                        $"Ders ayrıntısı alınamadı ({detailError ?? "bilinmeyen hata"}); katalog güncellendi, ders açılmadı. Tekrar deneyin.", null));
                    continue;
                }

                string? warning = null;
                if (detail.Outcomes.Count == 0)
                {
                    warning = "Bologna'da öğrenme çıktısı yok; mevcut çıktılar korundu.";
                }
                else if (!BolognaDiff.SameOutcomes(await LatestOutcomesAsync(course.Id, ct), detail.Outcomes))
                {
                    await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Bologna,
                        detail.Outcomes.Select(o => new NewOutcome(null, o)).ToList(), OutcomeSetNote, null, ct);
                    await db.SaveChangesAsync(ct);
                }

                var offering = new CourseOffering
                {
                    CourseId = course.Id,
                    TermId = term.Id,
                    LearningOutcomeSetId = await OfferingDefaults.LatestOutcomeSetIdAsync(db, course.Id, ct)
                };
                db.CourseOfferings.Add(offering);
                await db.SaveChangesAsync(ct);
                offeredCourseIds.Add(course.Id);
                audit.Record(AuditActions.OfferingCreated, nameof(CourseOffering), offering.Id,
                    newValues: new { offering.CourseId, offering.TermId, Source = "BolognaTermSetup" }, departmentId: departmentId);

                // Responsible = the list's coordinator (the detail page's when the list cell is empty).
                var instructor = InstructorNames.Parse(listedCourse.CoordinatorName ?? detail.CoordinatorName);
                string? responsibleName = null;
                var userCreated = false;
                var directoryMisses = 0;

                async Task<UserRef> EnsureUserAsync(InstructorName person)
                {
                    var key = person.FullName.ToUpper(TrCulture);
                    if (users.TryGetValue(key, out var existing)) return existing;
                    directory ??= await LoadDirectoryAsync(ct);
                    var entry = directory.GetValueOrDefault(InstructorNames.MatchKey(person.FullName));
                    var (created, emailFromDirectory) = await CreateStaffUserAsync(person, departmentId, entry, ct);
                    users[key] = created;
                    userCreated = true;
                    if (!emailFromDirectory) directoryMisses++;
                    return created;
                }

                async Task AssignAsync(UserRef user, StaffRole role)
                {
                    var staff = new OfferingStaff
                    {
                        OfferingId = offering.Id,
                        UserId = user.Id,
                        Role = role,
                        AssignedById = actorId,
                        AssignedAt = DateTime.UtcNow
                    };
                    db.OfferingStaff.Add(staff);
                    await db.SaveChangesAsync(ct);
                    audit.Record(AuditActions.StaffAssigned, nameof(OfferingStaff), staff.Id,
                        newValues: new { staff.OfferingId, staff.UserId, staff.Role, Source = "BolognaTermSetup" }, departmentId: departmentId);
                }

                var assigned = new HashSet<int>();
                if (instructor is null)
                {
                    warning = AppendWarning(warning, "Bologna'da koordinatör yok; sorumlu atanmadı.");
                }
                else
                {
                    var user = await EnsureUserAsync(instructor);
                    await AssignAsync(user, StaffRole.Responsible);
                    assigned.Add(user.Id);
                    responsibleName = user.FullName;
                }

                // The other "Öğretim Elemanı" rows of the detail page join the offering as assistants (Yardımcı).
                var assistantNames = new List<string>();
                foreach (var other in detail.Instructors.Where(i => i.Role == BolognaInstructorRole.Instructor))
                {
                    var person = InstructorNames.Parse(other.Name);
                    if (person is null) continue;
                    var user = await EnsureUserAsync(person);
                    if (!assigned.Add(user.Id)) continue;
                    await AssignAsync(user, StaffRole.Assistant);
                    assistantNames.Add(user.FullName);
                }

                if (directoryMisses > 0)
                {
                    warning = AppendWarning(warning, directoryMisses == 1
                        ? "Öğretim elemanı üniversite personel rehberinde bulunamadı; geçici e-posta atandı, Kullanıcılar'dan düzeltin."
                        : $"{directoryMisses} öğretim elemanı üniversite personel rehberinde bulunamadı; geçici e-posta atandı, Kullanıcılar'dan düzeltin.");
                }

                await db.SaveChangesAsync(ct);
                results.Add(new TermSetupResultItemDto(id, code, TermSetupStatus.Created, offering.Id, responsibleName, userCreated, null, warning)
                {
                    AssistantFullNames = assistantNames
                });
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The transaction rolls back on dispose; nothing of this call is kept.
            return ServiceResult<TermSetupResultDto>.Fail(ServiceErrorType.Conflict,
                "Katalog veya ders açılışları bu sırada değişti; listeyi yeniden getirip tekrar deneyin.");
        }

        return ServiceResult<TermSetupResultDto>.Ok(new TermSetupResultDto(results));
    }

    private static readonly System.Globalization.CultureInfo TrCulture = new("tr-TR");

    private static string AppendWarning(string? current, string next) => current is null ? next : $"{current} {next}";

    private async Task<ServiceResult<(string ProgramId, IReadOnlyList<BolognaListedCourse> Courses)>> LoadListAsync(
        int departmentId, AcademicTerm term, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        if (department is null)
            return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Fail(ServiceErrorType.NotFound, "Bölüm bulunamadı.");
        if (department.FacultyId != term.FacultyId)
            return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Fail(ServiceErrorType.Validation, "Dönem bu bölümün fakültesine ait değil.");
        if (string.IsNullOrWhiteSpace(department.BolognaProgramId))
            return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Fail(ServiceErrorType.Validation,
                "Bölümün Bologna program kimliği tanımlı değil.", ErrorCodes.BolognaProgramMissing);

        string html;
        try
        {
            html = await client.GetCourseListHtmlAsync(department.BolognaProgramId, ct);
        }
        catch (BolognaUnavailableException)
        {
            return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Fail(ServiceErrorType.Upstream,
                "Bologna sitesine şu an ulaşılamıyor; hiçbir değişiklik yapılmadı.", ErrorCodes.BolognaUnavailable);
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
            return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Fail(ServiceErrorType.Upstream,
                "Bologna ders listesi okunamadı; site yapısı değişmiş olabilir.", ErrorCodes.BolognaParseFailed);

        return ServiceResult<(string, IReadOnlyList<BolognaListedCourse>)>.Ok((department.BolognaProgramId, listed));
    }

    private async Task<Dictionary<string, (BolognaCourseDetail? Detail, string? Error)>> FetchDetailsAsync(
        string programId, IReadOnlyList<string> ids, CancellationToken ct)
    {
        // HTTP in parallel (max 4); DbContext work stays sequential.
        using var gate = new SemaphoreSlim(MaxParallelRequests);
        var fetches = ids.Select(async id =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var html = await client.GetCourseDetailHtmlAsync(programId, id, ct);
                try { return (id, detail: (BolognaCourseDetail?)BolognaHtmlParser.ParseCourseDetail(html), error: (string?)null); }
                catch (RegexMatchTimeoutException) { return (id, detail: (BolognaCourseDetail?)null, error: (string?)"Ayrıntı sayfası okunamadı."); }
            }
            catch (BolognaUnavailableException ex) { return (id, detail: (BolognaCourseDetail?)null, error: (string?)ex.Message); }
            finally { gate.Release(); }
        }).ToList();

        var results = await Task.WhenAll(fetches);
        return results.ToDictionary(r => r.id, r => (r.detail, r.error));
    }

    private async Task<Course> UpsertCourseAsync(
        int departmentId, Course? existing, BolognaListedCourse listed, BolognaCourseDetail? detail, CancellationToken ct)
    {
        if (existing is null)
        {
            var course = new Course { DepartmentId = departmentId };
            CopyFields(listed, detail, course);
            db.Courses.Add(course);
            await db.SaveChangesAsync(ct);
            audit.Record(AuditActions.CatalogCourseCreated, nameof(Course), course.Id,
                newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Ects, Source = "BolognaTermSetup" },
                departmentId: departmentId);
            return course;
        }

        var snapshot = new CatalogSnapshot(existing.Id, existing.CourseCode, existing.CourseName, existing.Semester, existing.Ects,
            existing.CourseType, existing.TheoryHours, existing.PracticeHours, existing.IsActiveInCatalog);
        if (BolognaDiff.Classify(listed, snapshot, detail?.TheoryHours, detail?.PracticeHours, false) == ImportChangeKind.Changed)
        {
            var old = new { existing.CourseCode, existing.CourseName, existing.Semester, existing.Ects, existing.CourseType, existing.TheoryHours, existing.PracticeHours, existing.IsActiveInCatalog };
            CopyFields(listed, detail, existing);
            audit.Record(AuditActions.CatalogCourseUpdated, nameof(Course), existing.Id, oldValues: old,
                newValues: new { existing.CourseCode, existing.CourseName, existing.Semester, existing.Ects, existing.CourseType, existing.TheoryHours, existing.PracticeHours, existing.IsActiveInCatalog },
                departmentId: departmentId);
        }

        existing.BolognaCourseId = listed.BolognaCourseId;
        await db.SaveChangesAsync(ct);
        return existing;
    }

    private static void CopyFields(BolognaListedCourse listed, BolognaCourseDetail? detail, Course course)
    {
        course.CourseCode = listed.Code;
        course.CourseName = listed.Name;
        course.Semester = listed.Semester;
        course.Ects = listed.Ects;
        course.CourseType = listed.CourseType;
        // Null hours mean "unknown"; keep what the catalog already has.
        if (detail?.TheoryHours is not null) course.TheoryHours = detail.TheoryHours;
        if (detail?.PracticeHours is not null) course.PracticeHours = detail.PracticeHours;
        course.BolognaCourseId = listed.BolognaCourseId;
        course.IsActiveInCatalog = true;
    }

    /// <summary>
    /// Staff account for an unmatched coordinator. Its password is an unusable random secret; the head issues a
    /// temporary password later through the normal reset flow.
    /// </summary>
    private async Task<(UserRef User, bool EmailFromDirectory)> CreateStaffUserAsync(
        InstructorName instructor, int departmentId, StaffDirectoryEntry? entry, CancellationToken ct)
    {
        string email;
        var emailFromDirectory = entry is not null && !await EmailTakenAsync(EmailNormalizer.Normalize(entry.Email), ct);
        if (emailFromDirectory)
        {
            email = entry!.Email;
        }
        else
        {
            // Not in the directory: a placeholder the head corrects later (the warning says so).
            var local = InstructorNames.EmailLocalPart(instructor.FullName);
            email = $"{local}@{EmailDomain}";
            for (var n = 2; await EmailTakenAsync(email, ct); n++)
            {
                email = $"{local}{n}@{EmailDomain}";
            }
        }

        string personnelId;
        do
        {
            personnelId = $"BLG{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";
        }
        while (await db.Users.AnyAsync(u => u.PersonnelId == personnelId, ct) || db.Users.Local.Any(u => u.PersonnelId == personnelId));

        var user = new User
        {
            PersonnelId = personnelId,
            FullName = instructor.FullName.Length > 150 ? instructor.FullName[..150] : instructor.FullName,
            Title = (instructor.Title ?? entry?.Title) is { Length: > 0 } title ? (title.Length > 100 ? title[..100] : title) : null,
            Email = EmailNormalizer.Normalize(email),
            HomeDepartmentId = departmentId,
            PasswordHash = hasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            MustChangePassword = true,
            EmailIsPlaceholder = !emailFromDirectory,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.UserCreated, nameof(User), user.Id,
            newValues: new { user.Email, user.PersonnelId, user.FullName, user.HomeDepartmentId, Source = "BolognaTermSetup",
                EmailSource = emailFromDirectory ? entry!.ProfileUrl : null },
            departmentId: departmentId);
        return (new UserRef(user.Id, user.FullName), emailFromDirectory);
    }

    private async Task<bool> EmailTakenAsync(string email, CancellationToken ct) =>
        await db.Users.AnyAsync(u => u.Email == email, ct) || db.Users.Local.Any(u => u.Email == email);

    /// <summary>The directory is optional: when it cannot be read, accounts get placeholder e-mails and a warning.</summary>
    private async Task<IReadOnlyDictionary<string, StaffDirectoryEntry>> LoadDirectoryAsync(CancellationToken ct)
    {
        try
        {
            return await staffDirectory.LoadAsync(ct);
        }
        catch (BolognaUnavailableException ex)
        {
            logger.LogWarning(ex, "Staff directory unavailable during term setup.");
            return new Dictionary<string, StaffDirectoryEntry>();
        }
    }

    private async Task<Dictionary<string, Course>> CatalogByCodeAsync(int departmentId, CancellationToken ct)
    {
        var courses = await db.Courses.Where(c => c.DepartmentId == departmentId).OrderBy(c => c.Id).ToListAsync(ct);
        return courses.GroupBy(c => BolognaDiff.NormalizeCode(c.CourseCode)).ToDictionary(g => g.Key, g => g.First());
    }

    private async Task<HashSet<int>> OfferedCourseIdsAsync(int departmentId, int termId, CancellationToken ct) =>
        (await db.CourseOfferings.Where(o => o.TermId == termId && o.Course.DepartmentId == departmentId)
            .Select(o => o.CourseId).ToListAsync(ct)).ToHashSet();

    /// <summary>Active users keyed by title-stripped, tr-TR upper-cased full name (first one wins on duplicates).</summary>
    private async Task<Dictionary<string, UserRef>> ActiveUsersByKeyAsync(CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Id)
            .Select(u => new UserRef(u.Id, u.FullName)).ToListAsync(ct);
        var map = new Dictionary<string, UserRef>();
        foreach (var user in users)
        {
            var key = InstructorNames.MatchKey(user.FullName);
            if (key.Length > 0) map.TryAdd(key, user);
        }

        return map;
    }

    private async Task<IReadOnlyList<string>> LatestOutcomesAsync(int courseId, CancellationToken ct) =>
        await db.LearningOutcomeSets.AsNoTracking()
            .Where(s => s.CourseId == courseId)
            .OrderByDescending(s => s.VersionNo)
            .Select(s => s.Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Description).ToList())
            .FirstOrDefaultAsync(ct) ?? [];

    private static ServiceResult<T> Fail<T>(ServiceResult<(string ProgramId, IReadOnlyList<BolognaListedCourse> Courses)> failed) =>
        ServiceResult<T>.Fail(failed.ErrorType!.Value, failed.Error!, failed.Code);
}
