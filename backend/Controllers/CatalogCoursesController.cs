using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Controllers;

/// <summary>Bölüm ders kataloğu. Görüntüleme tüm personele açık; ekleme/düzenleme Dekanlık ve ilgili bölüm başkanı.</summary>
[Route("api/catalog-courses")]
public sealed class CatalogCoursesController(
    AppDbContext db,
    IAccessScopeService access,
    IAuditLogger audit) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CatalogCourseDto>>> List(
        [FromQuery] int? departmentId, [FromQuery] string? search, CancellationToken ct)
    {
        var query = db.Courses.AsNoTracking();
        if (departmentId is not null)
        {
            query = query.Where(c => c.DepartmentId == departmentId);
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

    private static string NormalizeCode(string code) =>
        new string(code.Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant();

    private static IQueryable<CatalogCourseDto> Project(IQueryable<Course> query) =>
        query.Select(c => new CatalogCourseDto(
            c.Id, c.DepartmentId, c.Department.Name, c.CourseCode, c.CourseName,
            c.Semester, c.Credit, c.Ects, c.Offerings.Count));
}
