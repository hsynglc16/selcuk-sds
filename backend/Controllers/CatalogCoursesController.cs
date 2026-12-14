using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Controllers;

/// <summary>Bölüm ders kataloğu. Görüntüleme tüm personele açık; ekleme/düzenleme Dekanlık ve ilgili bölüm başkanı.</summary>
[Route("api/catalog-courses")]
public sealed class CatalogCoursesController(
    AppDbContext db,
    IAccessScopeService access,
    IAuditLogger audit,
    IOutcomeSetService outcomeSets) : ApiControllerBase
{
    /// <summary>Bölüm Paneli kataloğu: yalnızca bölüm başkanı, kendi bölüm(ler)i için (Dekanlık 403 alır).</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CatalogCourseDto>>> List(
        [FromQuery] int? departmentId, [FromQuery] string? search, CancellationToken ct)
    {
        var query = db.Courses.AsNoTracking();
        if (departmentId is not null)
        {
            if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct) is { } denied)
            {
                return denied;
            }

            query = query.Where(c => c.DepartmentId == departmentId);
        }
        else
        {
            var heads = (await access.GetProfileAsync(ct)).HeadOfDepartmentIds.ToList();
            if (heads.Count == 0)
            {
                return Failure(ServiceErrorType.Forbidden, NoPermissionMessage, ErrorCodes.ForbiddenScope);
            }

            query = query.Where(c => heads.Contains(c.DepartmentId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = db.Database.IsNpgsql()
                ? query.Where(c => EF.Functions.ILike(c.CourseCode, $"%{term}%") || EF.Functions.ILike(c.CourseName, $"%{term}%"))
                : query.Where(c => c.CourseCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                   c.CourseName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return Ok(await Project(query.OrderBy(c => c.CourseCode)).ToListAsync(ct));
    }

    [HttpPost]
    public async Task<ActionResult<CatalogCourseDto>> Create([FromBody] SaveCatalogCourseRequest request, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: request.DepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (!await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct))
        {
            return Failure(ServiceErrorType.Validation, "Bölüm bulunamadı.");
        }

        var code = NormalizeCode(request.CourseCode);
        if (await db.Courses.AnyAsync(c => c.DepartmentId == request.DepartmentId && c.CourseCode == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} dersi bu bölümün kataloğunda zaten var.");
        }

        var course = new Course
        {
            DepartmentId = request.DepartmentId,
            CourseCode = code,
            CourseName = request.CourseName.Trim(),
            Semester = request.Semester,
            Credit = request.Credit,
            Ects = request.Ects
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.CatalogCourseCreated, nameof(Course), course.Id,
            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects },
            departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.Courses.AsNoTracking().Where(c => c.Id == course.Id)).FirstAsync(ct));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CatalogCourseDto>> Update(int id, [FromBody] SaveCatalogCourseRequest request, CancellationToken ct)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (course is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: course.DepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (request.DepartmentId != course.DepartmentId)
        {
            return Failure(ServiceErrorType.Validation, "Dersin bölümü değiştirilemez.");
        }

        var code = NormalizeCode(request.CourseCode);
        if (await db.Courses.AnyAsync(c => c.Id != id && c.DepartmentId == course.DepartmentId && c.CourseCode == code, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{code} dersi bu bölümün kataloğunda zaten var.");
        }

        var old = new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects };
        course.CourseCode = code;
        course.CourseName = request.CourseName.Trim();
        course.Semester = request.Semester;
        course.Credit = request.Credit;
        course.Ects = request.Ects;
        audit.Record(AuditActions.CatalogCourseUpdated, nameof(Course), course.Id, oldValues: old,
            newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Credit, course.Ects },
            departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.Courses.AsNoTracking().Where(c => c.Id == id)).FirstAsync(ct));
    }

    /// <summary>All outcome-set versions of a catalog course, newest first. Open to all staff (offering pages use it).</summary>
    [HttpGet("{id:int}/outcome-sets")]
    public async Task<ActionResult<IReadOnlyList<LearningOutcomeSetDto>>> OutcomeSets(int id, CancellationToken ct)
    {
        if (!await db.Courses.AnyAsync(c => c.Id == id, ct))
        {
            return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        }

        var sets = await db.LearningOutcomeSets.AsNoTracking()
            .Where(s => s.CourseId == id)
            .OrderByDescending(s => s.VersionNo)
            .Select(s => new LearningOutcomeSetDto(
                s.Id, s.CourseId, s.VersionNo, s.Source, s.Note, s.CreatedAt,
                db.Users.Where(u => u.Id == s.CreatedById).Select(u => u.FullName).FirstOrDefault(),
                s.Outcomes.OrderBy(o => o.OrderNo)
                    .Select(o => new LearningOutcomeItemDto(o.Id, o.Code, o.OrderNo, o.Description))
                    .ToList()))
            .ToListAsync(ct);
        return Ok(sets);
    }

    /// <summary>Creates a new manual outcome-set version; Draft-term offerings move to it.</summary>
    [HttpPost("{id:int}/outcome-sets")]
    public async Task<ActionResult<LearningOutcomeSetDto>> CreateOutcomeSet(int id, [FromBody] CreateOutcomeSetRequest request, CancellationToken ct)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (course is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: course.DepartmentId), ct) is { } denied)
        {
            return denied;
        }

        if (request.Outcomes is null || request.Outcomes.Count == 0 ||
            request.Outcomes.Any(o => o is null || string.IsNullOrWhiteSpace(o.Description)))
        {
            return Failure(ServiceErrorType.Validation, "Öğrenme çıktısı açıklaması boş olamaz.");
        }

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var set = await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Manual,
            request.Outcomes.Select(o => new NewOutcome(o.Code, o.Description)).ToList(), request.Note, null, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (db.IsOutcomeSetVersionClash(ex))
        {
            // A concurrent request created the same version number first; the transaction rolls back on dispose.
            return Failure(ServiceErrorType.Conflict, "Bu ders için aynı anda başka bir çıktı sürümü oluşturuldu; sayfayı yenileyip tekrar deneyin.");
        }

        if (tx is not null) await tx.CommitAsync(ct);

        var createdBy = await db.Users.Where(u => u.Id == set.CreatedById).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return Ok(new LearningOutcomeSetDto(set.Id, set.CourseId, set.VersionNo, set.Source, set.Note, set.CreatedAt, createdBy,
            set.Outcomes.OrderBy(o => o.OrderNo).Select(o => new LearningOutcomeItemDto(o.Id, o.Code, o.OrderNo, o.Description)).ToList()));
    }

    private static string NormalizeCode(string code) =>
        new string(code.Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant();

    private static IQueryable<CatalogCourseDto> Project(IQueryable<Course> query) =>
        query.Select(c => new CatalogCourseDto(
            c.Id, c.DepartmentId, c.Department.Name, c.CourseCode, c.CourseName,
            c.Semester, c.Credit, c.Ects, c.Offerings.Count,
            c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog,
            c.OutcomeSets.Max(s => (int?)s.VersionNo),
            c.OutcomeSets.OrderByDescending(s => s.VersionNo).Select(s => (OutcomeSetSource?)s.Source).FirstOrDefault()));
}
