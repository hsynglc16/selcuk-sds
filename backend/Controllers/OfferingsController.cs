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

/// <summary>
/// Ders açılışları, ders ekibi, sınav oluşturma ve dönem değerlendirmesi.
/// {offeringId} içeren tüm uçlar ScopeAuthorizationFilter ile korunur.
/// </summary>
[Route("api/offerings")]
public sealed class OfferingsController(
    AppDbContext db,
    IAccessScopeService access,
    ICurrentUser currentUser,
    IAuditLogger audit,
    IScoringService scoringService,
    IOutcomeSetService outcomeSets,
    ILogger<OfferingsController> logger) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OfferingDto>>> List([FromQuery] int? termId, [FromQuery] bool mine, CancellationToken ct)
    {
        var query = await access.VisibleOfferingsAsync(ct);
        if (mine)
        {
            var own = (await access.GetProfileAsync(ct)).OfferingRoles.Keys.ToList();
            query = query.Where(o => own.Contains(o.Id));
        }

        if (termId is not null)
        {
            query = query.Where(o => o.TermId == termId);
        }

        return Ok(await Project(query.OrderByDescending(o => o.Term.AcademicYear).ThenBy(o => o.Course.CourseCode)).ToListAsync(ct));
    }

    [HttpGet("{offeringId:int}")]
    public async Task<ActionResult<OfferingDto>> Get(int offeringId, CancellationToken ct) =>
        Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));

    [HttpPost]
    public async Task<ActionResult<OfferingDto>> Create([FromBody] CreateOfferingRequest request, CancellationToken ct)
    {
        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CourseId, ct);
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TermId, ct);
        if (course is null || term is null)
        {
            return Failure(ServiceErrorType.Validation, "Ders veya dönem bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.CreateOffering, new AccessTarget(course.DepartmentId, null, term.Status), ct) is { } denied)
        {
            return denied;
        }

        if (await db.CourseOfferings.AnyAsync(o => o.CourseId == course.Id && o.TermId == term.Id, ct))
        {
            return Failure(ServiceErrorType.Conflict, $"{course.CourseCode} bu dönem için zaten açılmış.");
        }

        var latestSetId = await OfferingDefaults.LatestOutcomeSetIdAsync(db, course.Id, ct);
        var offering = new CourseOffering { CourseId = course.Id, TermId = term.Id, LearningOutcomeSetId = latestSetId };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.CourseOfferings.Add(offering);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.OfferingCreated, nameof(CourseOffering), offering.Id,
            newValues: new { offering.CourseId, offering.TermId }, departmentId: course.DepartmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offering.Id)).FirstAsync(ct));
    }

    /// <summary>
    /// Deletes an offering opened by mistake (department head / Dekanlık, term not closed). Refused while it has exams
    /// or MÜDEK actions, so no student result is ever deleted this way. The catalog course is kept.
    /// </summary>
    [HttpDelete("{offeringId:int}")]
    [ScopePermission(Permission.CreateOffering)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int offeringId, CancellationToken ct)
    {
        var offering = await db.CourseOfferings.Include(o => o.Course).Include(o => o.Staff)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var examCount = await db.Exams.CountAsync(e => e.OfferingId == offeringId, ct);
        if (examCount > 0)
        {
            return Failure(ServiceErrorType.Conflict,
                $"{offering.Course.CourseCode} açılışında {examCount} sınav var; öğrenci sonuçlarını korumak için ders silinemez. Önce sınavları silin.");
        }

        if (await db.ImprovementActions.AnyAsync(a => a.OfferingId == offeringId, ct))
        {
            return Failure(ServiceErrorType.Conflict,
                $"{offering.Course.CourseCode} açılışında MÜDEK iyileştirme kaydı var; ders silinemez.");
        }

        var old = new
        {
            offering.CourseId,
            offering.Course.CourseCode,
            offering.TermId,
            Staff = offering.Staff.Select(s => new { s.UserId, s.Role }).ToList()
        };
        db.CourseOfferings.Remove(offering);
        audit.Record(AuditActions.OfferingDeleted, nameof(CourseOffering), offeringId, oldValues: old,
            departmentId: offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Moves an Active-term offering to the course's latest outcome set (clears its exam mappings).</summary>
    [HttpPost("{offeringId:int}/outcome-set/upgrade")]
    [ScopePermission(Permission.UpgradeOfferingOutcomeSet)]
    public async Task<ActionResult<OfferingOutcomeSetDto>> UpgradeOutcomeSet(int offeringId, CancellationToken ct)
    {
        var context = await access.GetOfferingContextAsync(offeringId, ct);
        if (context is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        if (await EnsureAsync(access, Permission.UpgradeOfferingOutcomeSet, context.ToTarget(), ct) is { } denied)
        {
            return denied;
        }

        return FromResult(await outcomeSets.UpgradeOfferingAsync(offeringId, ct));
    }

    [HttpPost("{offeringId:int}/responsibles")]
    [ScopePermission(Permission.AssignResponsible)]
    public Task<ActionResult<OfferingDto>> AddResponsible(int offeringId, [FromBody] AssignStaffRequest request, CancellationToken ct) =>
        AddStaffAsync(offeringId, request.UserId, StaffRole.Responsible, ct);

    [HttpPost("{offeringId:int}/assistants")]
    [ScopePermission(Permission.AssignAssistant)]
    public Task<ActionResult<OfferingDto>> AddAssistant(int offeringId, [FromBody] AssignStaffRequest request, CancellationToken ct) =>
        AddStaffAsync(offeringId, request.UserId, StaffRole.Assistant, ct);

    [HttpDelete("{offeringId:int}/responsibles/{staffId:int}")]
    [ScopePermission(Permission.AssignResponsible)]
    public Task<ActionResult<OfferingDto>> RemoveResponsible(int offeringId, int staffId, CancellationToken ct) =>
        RemoveStaffAsync(offeringId, staffId, StaffRole.Responsible, ct);

    [HttpDelete("{offeringId:int}/assistants/{staffId:int}")]
    [ScopePermission(Permission.AssignAssistant)]
    public Task<ActionResult<OfferingDto>> RemoveAssistant(int offeringId, int staffId, CancellationToken ct) =>
        RemoveStaffAsync(offeringId, staffId, StaffRole.Assistant, ct);

    [HttpGet("{offeringId:int}/exams")]
    public async Task<ActionResult<IReadOnlyList<ExamSummaryDto>>> ListExams(int offeringId, CancellationToken ct) =>
        Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.OfferingId == offeringId).OrderBy(e => e.ExamType)).ToListAsync(ct));

    /// <summary>Ders açılışı için sınav (Vize / Final / Bütünleme) başlatır veya mevcut sınavı döner.</summary>
    [HttpPost("{offeringId:int}/exams")]
    public async Task<ActionResult<ExamSummaryDto>> CreateOrGetExam(int offeringId, [FromBody] CreateExamRequest request, CancellationToken ct)
    {
        var existing = await db.Exams.FirstOrDefaultAsync(e => e.OfferingId == offeringId && e.ExamType == request.ExamType, ct);
        if (existing is not null)
        {
            if (existing.EvaluationType != request.EvaluationType)
            {
                existing.EvaluationType = request.EvaluationType;
                if (request.QuestionCount > 0 && !existing.IsCompleted)
                {
                    existing.QuestionCount = request.QuestionCount;
                }

                await db.SaveChangesAsync(ct);
            }

            return Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == existing.Id)).FirstAsync(ct));
        }

        // Exams are entered in order: Final needs a completed Midterm, Makeup needs a completed Final.
        if (PrerequisiteOf(request.ExamType) is { } prerequisite &&
            !await db.Exams.AnyAsync(e => e.OfferingId == offeringId && e.ExamType == prerequisite && e.IsCompleted, ct))
        {
            return Failure(ServiceErrorType.Conflict, prerequisite == ExamType.Midterm
                ? "Vize sınavının girişi tamamlanmadan Final sınavı girilemez."
                : "Final sınavının girişi tamamlanmadan Bütünleme sınavı girilemez.");
        }

        var exam = new Exam
        {
            OfferingId = offeringId,
            ExamType = request.ExamType,
            EvaluationType = request.EvaluationType,
            MaxScore = request.MaxScore > 0 ? request.MaxScore : 100m,
            QuestionCount = request.QuestionCount > 0 ? request.QuestionCount : 25,
            BookletCount = request.BookletCount is >= 1 and <= 26 ? request.BookletCount : 1,
            DistributePointsDynamically = request.DistributePointsDynamically,
            AllowMultipleCorrectOptions = request.AllowMultipleCorrectOptions,
            CurrentStep = 1,
            IsCompleted = false
        };

        db.Exams.Add(exam);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Ders açılışı {OfferingId} için {ExamType} sınavı ({ExamId}) oluşturuldu.", offeringId, request.ExamType, exam.Id);

        return Ok(await ExamProjections.Summary(db.Exams.AsNoTracking().Where(e => e.Id == exam.Id)).FirstAsync(ct));
    }

    /// <summary>The exam whose entry must be completed before an exam of the given type can be started.</summary>
    private static ExamType? PrerequisiteOf(ExamType type) => type switch
    {
        ExamType.Final => ExamType.Midterm,
        ExamType.Makeup => ExamType.Final,
        _ => null
    };

    [HttpGet("{offeringId:int}/term-evaluation")]
    public async Task<ActionResult<TermEvaluationResponse>> GetTermEvaluation(int offeringId, CancellationToken ct) =>
        FromResult(await scoringService.GetTermEvaluationAsync(offeringId, ct));

    [HttpGet("{offeringId:int}/term-evaluation/export-excel")]
    public async Task<IActionResult> ExportTermEvaluationExcel(int offeringId, CancellationToken ct)
    {
        var result = await scoringService.ExportTermEvaluationExcelAsync(offeringId, ct);
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var (content, fileName) = result.Value;
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private async Task<ActionResult<OfferingDto>> AddStaffAsync(int offeringId, int userId, StaffRole role, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct))
        {
            return Failure(ServiceErrorType.Validation, "Kullanıcı bulunamadı veya pasif.");
        }

        if (await db.OfferingStaff.AnyAsync(s => s.OfferingId == offeringId && s.UserId == userId && s.RevokedAt == null, ct))
        {
            return Failure(ServiceErrorType.Conflict, "Kullanıcı bu derste zaten görevli.");
        }

        var departmentId = await db.CourseOfferings.Where(o => o.Id == offeringId).Select(o => o.Course.DepartmentId).FirstAsync(ct);
        var staff = new OfferingStaff
        {
            OfferingId = offeringId,
            UserId = userId,
            Role = role,
            AssignedById = currentUser.RequireUserId(),
            AssignedAt = DateTime.UtcNow
        };

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        db.OfferingStaff.Add(staff);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.StaffAssigned, nameof(OfferingStaff), staff.Id,
            newValues: new { staff.OfferingId, staff.UserId, staff.Role }, departmentId: departmentId);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));
    }

    private async Task<ActionResult<OfferingDto>> RemoveStaffAsync(int offeringId, int staffId, StaffRole role, CancellationToken ct)
    {
        var staff = await db.OfferingStaff.Include(s => s.Offering).ThenInclude(o => o.Course)
            .FirstOrDefaultAsync(s => s.Id == staffId && s.OfferingId == offeringId && s.Role == role && s.RevokedAt == null, ct);
        if (staff is null)
        {
            return Failure(ServiceErrorType.NotFound, "Ders ekibi kaydı bulunamadı.");
        }

        if (role == StaffRole.Responsible &&
            await db.OfferingStaff.CountAsync(s => s.OfferingId == offeringId && s.Role == StaffRole.Responsible && s.RevokedAt == null, ct) <= 1)
        {
            return Failure(ServiceErrorType.Conflict, "Dersin en az bir sorumlu öğretim elemanı kalmalıdır.");
        }

        staff.RevokedAt = DateTime.UtcNow;
        staff.RevokedById = currentUser.RequireUserId();
        audit.Record(AuditActions.StaffRevoked, nameof(OfferingStaff), staff.Id,
            oldValues: new { staff.OfferingId, staff.UserId, staff.Role }, departmentId: staff.Offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return Ok(await Project(db.CourseOfferings.AsNoTracking().Where(o => o.Id == offeringId)).FirstAsync(ct));
    }

    private static IQueryable<OfferingDto> Project(IQueryable<CourseOffering> query) =>
        query.Select(o => new OfferingDto(
            o.Id,
            o.CourseId,
            o.Course.CourseCode,
            o.Course.CourseName,
            o.Course.DepartmentId,
            o.Course.Department.Name,
            o.TermId,
            o.Term.AcademicYear,
            o.Term.Season,
            o.Term.Status,
            o.Staff.Where(s => s.RevokedAt == null)
                .OrderBy(s => s.Role).ThenBy(s => s.User.FullName)
                .Select(s => new StaffMemberDto(s.Id, s.UserId, s.User.FullName, s.User.Title, s.User.Email, s.Role, s.AssignedAt))
                .ToList(),
            o.Exams.Count,
            o.LearningOutcomeSetId,
            o.LearningOutcomeSet != null ? o.LearningOutcomeSet.VersionNo : null,
            o.Course.OutcomeSets.Max(s => (int?)s.VersionNo)));
}
