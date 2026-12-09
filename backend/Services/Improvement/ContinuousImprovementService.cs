using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Improvement;

public interface IContinuousImprovementService
{
    Task<ServiceResult<ImprovementActionsResponse>> GetActionsAsync(int offeringId, CancellationToken ct = default);
    Task<ServiceResult<ImprovementActionDto>> CreateActionAsync(int offeringId, CreateImprovementActionRequest request, CancellationToken ct = default);
    Task<ServiceResult<ImprovementActionDto>> UpdateActionAsync(int offeringId, int actionId, UpdateImprovementActionRequest request, CancellationToken ct = default);
    Task<ServiceResult<QuestionBankResponse>> GetQuestionBankAsync(int offeringId, CancellationToken ct = default);
    Task<ServiceResult<QuestionBankItemDto>> CreateQuestionAsync(int offeringId, CreateQuestionBankItemRequest request, CancellationToken ct = default);
    Task<ServiceResult<QuestionBankItemDto>> AddUsageAsync(int offeringId, int itemId, AddQuestionUsageRequest request, CancellationToken ct = default);
}

/// <summary>
/// MÜDEK improvement actions and the question bank (yönerge §5 "Sürekli iyileştirme ve soru bankası").
/// Both are kept per course; success figures are computed live from exam analyses, so they always equal the screens.
/// Only aggregate rates cross term boundaries — no student data.
/// </summary>
public sealed class ContinuousImprovementService(
    AppDbContext db,
    IScoringService scoring,
    ICurrentUser currentUser,
    IAuditLogger audit) : IContinuousImprovementService
{
    private readonly Dictionary<int, ExamAnalysisResponse?> analysisCache = [];

    // ==================== MÜDEK ====================

    public async Task<ServiceResult<ImprovementActionsResponse>> GetActionsAsync(int offeringId, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<ImprovementActionsResponse>();

        var current = await OutcomeRatesAsync(offering, ct);
        var actions = await LoadActionsAsync(offering.CourseId, ct);
        return ServiceResult<ImprovementActionsResponse>.Ok(new ImprovementActionsResponse(
            offering.Id, offering.Course.CourseCode, offering.Course.CourseName,
            TermLabels.Format(offering.Term.AcademicYear, offering.Term.Season), current, actions));
    }

    public async Task<ServiceResult<ImprovementActionDto>> CreateActionAsync(
        int offeringId, CreateImprovementActionRequest request, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<ImprovementActionDto>();

        if (request.SourceSuggestionId is { } sid &&
            !await db.ImprovementSuggestions.AnyAsync(s => s.Id == sid && s.Exam.OfferingId == offeringId, ct))
        {
            return ServiceResult<ImprovementActionDto>.Fail(ServiceErrorType.Validation, "Öneri bu ders açılışına ait değil.");
        }

        var action = new ImprovementAction
        {
            CourseId = offering.CourseId,
            OfferingId = offering.Id,
            OutcomeCode = string.IsNullOrWhiteSpace(request.OutcomeCode) ? null : request.OutcomeCode.Trim(),
            Finding = request.Finding.Trim(),
            Action = request.Action.Trim(),
            BaselineRate = request.BaselineRate,
            SourceSuggestionId = request.SourceSuggestionId,
            CreatedById = currentUser.UserId
        };
        db.ImprovementActions.Add(action);
        await db.SaveChangesAsync(ct);
        audit.Record(AuditActions.ImprovementActionSaved, "ImprovementAction", action.Id,
            newValues: new { action.OutcomeCode, action.Action, action.Status }, departmentId: offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return ServiceResult<ImprovementActionDto>.Ok((await LoadActionsAsync(offering.CourseId, ct)).Single(a => a.Id == action.Id));
    }

    public async Task<ServiceResult<ImprovementActionDto>> UpdateActionAsync(
        int offeringId, int actionId, UpdateImprovementActionRequest request, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<ImprovementActionDto>();
        var action = await db.ImprovementActions.FirstOrDefaultAsync(a => a.Id == actionId && a.CourseId == offering.CourseId, ct);
        if (action is null) return NotFound<ImprovementActionDto>();

        var old = new { action.Action, action.Status, action.EffectNote };
        action.Finding = request.Finding.Trim();
        action.Action = request.Action.Trim();
        action.Status = request.Status;
        action.EffectNote = string.IsNullOrWhiteSpace(request.EffectNote) ? null : request.EffectNote.Trim();
        action.UpdatedAt = DateTime.UtcNow;
        audit.Record(AuditActions.ImprovementActionSaved, "ImprovementAction", action.Id, old,
            new { action.Action, action.Status, action.EffectNote }, departmentId: offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);

        return ServiceResult<ImprovementActionDto>.Ok((await LoadActionsAsync(offering.CourseId, ct)).Single(a => a.Id == action.Id));
    }

    private async Task<List<ImprovementActionDto>> LoadActionsAsync(int courseId, CancellationToken ct)
    {
        var actions = await db.ImprovementActions.AsNoTracking()
            .Include(a => a.Offering).ThenInclude(o => o.Term)
            .Where(a => a.CourseId == courseId)
            .OrderByDescending(a => a.Offering.Term.StartDate).ThenByDescending(a => a.Id)
            .ToListAsync(ct);
        if (actions.Count == 0) return [];

        var userIds = actions.Where(a => a.CreatedById != null).Select(a => a.CreatedById!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var offerings = await db.CourseOfferings.AsNoTracking()
            .Include(o => o.Course).Include(o => o.Term)
            .Where(o => o.CourseId == courseId)
            .ToListAsync(ct);
        var ratesByOffering = new Dictionary<int, List<OutcomeRateDto>>();
        async Task<List<OutcomeRateDto>> Rates(CourseOffering o) =>
            ratesByOffering.TryGetValue(o.Id, out var r) ? r : ratesByOffering[o.Id] = await OutcomeRatesAsync(o, ct);

        var result = new List<ImprovementActionDto>();
        foreach (var a in actions)
        {
            var followUps = new List<ActionFollowUpDto>();
            if (a.OutcomeCode is not null)
            {
                foreach (var later in offerings.Where(o => o.Term.StartDate > a.Offering.Term.StartDate).OrderBy(o => o.Term.StartDate))
                {
                    var rate = (await Rates(later)).FirstOrDefault(x => x.Code == a.OutcomeCode)?.SuccessRate;
                    followUps.Add(new ActionFollowUpDto(later.Id, TermLabels.Format(later.Term.AcademicYear, later.Term.Season), rate,
                        rate is not null && a.BaselineRate is not null ? Math.Round(rate.Value - a.BaselineRate.Value, 2) : null));
                }
            }

            result.Add(new ImprovementActionDto(a.Id, a.OfferingId, TermLabels.Format(a.Offering.Term.AcademicYear, a.Offering.Term.Season),
                a.OutcomeCode, a.Finding, a.Action, a.BaselineRate, a.Status, a.EffectNote, a.SourceSuggestionId,
                a.CreatedById is { } uid ? names.GetValueOrDefault(uid) : null, a.CreatedAt, followUps));
        }

        return result;
    }

    /// <summary>Outcome success of an offering: mean over its completed exams that measure the outcome (matched by code).</summary>
    private async Task<List<OutcomeRateDto>> OutcomeRatesAsync(CourseOffering offering, CancellationToken ct)
    {
        if (offering.LearningOutcomeSetId is null) return [];
        var outcomes = await db.LearningOutcomes.AsNoTracking()
            .Where(o => o.LearningOutcomeSetId == offering.LearningOutcomeSetId)
            .OrderBy(o => o.OrderNo)
            .ToListAsync(ct);
        var rates = outcomes.ToDictionary(o => o.Id, _ => new List<decimal>());

        foreach (var examId in await CompletedExamIdsAsync(offering.Id, ct))
        {
            var analysis = await AnalysisAsync(examId, ct);
            foreach (var lo in analysis?.LearningOutcomes ?? [])
            {
                if (lo.MappedQuestionNumbers.Count > 0 && rates.TryGetValue(lo.Id, out var list)) list.Add(lo.SuccessRate);
            }
        }

        return outcomes.Select(o => rates[o.Id].Count == 0
            ? new OutcomeRateDto(o.Code, o.Description, null, false)
            : new OutcomeRateDto(o.Code, o.Description, Math.Round(rates[o.Id].Average(), 2, MidpointRounding.AwayFromZero), true)).ToList();
    }

    // ==================== QUESTION BANK ====================

    public async Task<ServiceResult<QuestionBankResponse>> GetQuestionBankAsync(int offeringId, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<QuestionBankResponse>();

        var exams = await db.Exams.AsNoTracking().Where(e => e.OfferingId == offeringId).OrderBy(e => e.Id).ToListAsync(ct);
        var items = await db.QuestionBankItems.AsNoTracking()
            .Where(i => i.CourseId == offering.CourseId)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => i.Id)
            .ToListAsync(ct);

        var dtos = new List<QuestionBankItemDto>();
        foreach (var id in items) dtos.Add(await ItemDtoAsync(id, ct));

        return ServiceResult<QuestionBankResponse>.Ok(new QuestionBankResponse(
            offering.CourseId, offering.Course.CourseCode, offering.Course.CourseName,
            exams.Select(e => new ExamOptionDto(e.Id, ExamLabel(e.ExamType), e.QuestionCount)).ToList(), dtos));
    }

    public async Task<ServiceResult<QuestionBankItemDto>> CreateQuestionAsync(
        int offeringId, CreateQuestionBankItemRequest request, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<QuestionBankItemDto>();

        Exam? exam = null;
        if (request.ExamId is not null || request.QuestionNumber is not null)
        {
            if (request.ExamId is null || request.QuestionNumber is null)
            {
                return ServiceResult<QuestionBankItemDto>.Fail(ServiceErrorType.Validation, "Sınav ve soru numarası birlikte seçilmelidir.");
            }

            exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == request.ExamId && e.OfferingId == offeringId, ct);
            if (exam is null || request.QuestionNumber > exam.QuestionCount)
            {
                return ServiceResult<QuestionBankItemDto>.Fail(ServiceErrorType.Validation, "Sınav veya soru numarası bu ders açılışında geçersiz.");
            }
        }

        var item = new QuestionBankItem
        {
            CourseId = offering.CourseId,
            Text = request.Text.Trim(),
            OptionsText = Clean(request.OptionsText),
            CorrectAnswer = Clean(request.CorrectAnswer)?.ToUpperInvariant(),
            Points = request.Points,
            OutcomeCodes = Clean(request.OutcomeCodes),
            CreatedById = currentUser.UserId
        };
        if (exam is not null) item.Usages.Add(new QuestionBankUsage { ExamId = exam.Id, QuestionNumber = request.QuestionNumber!.Value });
        db.QuestionBankItems.Add(item);
        await db.SaveChangesAsync(ct);
        return ServiceResult<QuestionBankItemDto>.Ok(await ItemDtoAsync(item.Id, ct));
    }

    public async Task<ServiceResult<QuestionBankItemDto>> AddUsageAsync(
        int offeringId, int itemId, AddQuestionUsageRequest request, CancellationToken ct = default)
    {
        var offering = await LoadOfferingAsync(offeringId, ct);
        if (offering is null) return NotFound<QuestionBankItemDto>();
        var item = await db.QuestionBankItems.FirstOrDefaultAsync(i => i.Id == itemId && i.CourseId == offering.CourseId, ct);
        if (item is null) return NotFound<QuestionBankItemDto>();
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == request.ExamId && e.OfferingId == offeringId, ct);
        if (exam is null || request.QuestionNumber > exam.QuestionCount)
        {
            return ServiceResult<QuestionBankItemDto>.Fail(ServiceErrorType.Validation, "Sınav veya soru numarası bu ders açılışında geçersiz.");
        }

        if (await db.QuestionBankUsages.AnyAsync(u => u.ItemId == itemId && u.ExamId == exam.Id, ct))
        {
            return ServiceResult<QuestionBankItemDto>.Fail(ServiceErrorType.Conflict, "Bu soru bu sınavda zaten kayıtlı.");
        }

        db.QuestionBankUsages.Add(new QuestionBankUsage { ItemId = itemId, ExamId = exam.Id, QuestionNumber = request.QuestionNumber });
        await db.SaveChangesAsync(ct);
        return ServiceResult<QuestionBankItemDto>.Ok(await ItemDtoAsync(itemId, ct));
    }

    private async Task<QuestionBankItemDto> ItemDtoAsync(int itemId, CancellationToken ct)
    {
        var item = await db.QuestionBankItems.AsNoTracking()
            .Include(i => i.Usages).ThenInclude(u => u.Exam).ThenInclude(e => e.Offering).ThenInclude(o => o.Term)
            .SingleAsync(i => i.Id == itemId, ct);

        var usages = new List<QuestionUsageDto>();
        foreach (var u in item.Usages.OrderBy(u => u.Exam.Offering.Term.StartDate).ThenBy(u => u.ExamId))
        {
            var analysis = u.Exam.IsCompleted ? await AnalysisAsync(u.ExamId, ct) : null;
            var q = analysis?.Questions.FirstOrDefault(x => x.QuestionNumber == u.QuestionNumber && !x.IsCancelled);
            usages.Add(new QuestionUsageDto(u.ExamId, u.Exam.OfferingId,
                TermLabels.Format(u.Exam.Offering.Term.AcademicYear, u.Exam.Offering.Term.Season),
                ExamLabel(u.Exam.ExamType), u.QuestionNumber, q?.AccuracyRate, analysis?.ParticipatedStudents ?? 0));
        }

        var withData = usages.Where(u => u.SuccessRate is not null).ToList();
        return new QuestionBankItemDto(item.Id, item.Text, item.OptionsText, item.CorrectAnswer, item.Points, item.OutcomeCodes,
            item.CreatedAt,
            withData.Count == 0 ? null : Math.Round(withData.Average(u => u.SuccessRate!.Value), 2, MidpointRounding.AwayFromZero),
            usages);
    }

    // ==================== HELPERS ====================

    private Task<CourseOffering?> LoadOfferingAsync(int offeringId, CancellationToken ct) =>
        db.CourseOfferings.AsNoTracking().Include(o => o.Course).Include(o => o.Term).FirstOrDefaultAsync(o => o.Id == offeringId, ct);

    private Task<List<int>> CompletedExamIdsAsync(int offeringId, CancellationToken ct) =>
        db.Exams.AsNoTracking().Where(e => e.OfferingId == offeringId && e.IsCompleted).OrderBy(e => e.Id).Select(e => e.Id).ToListAsync(ct);

    private async Task<ExamAnalysisResponse?> AnalysisAsync(int examId, CancellationToken ct)
    {
        if (analysisCache.TryGetValue(examId, out var cached)) return cached;
        var result = await scoring.GetExamAnalysisAsync(examId, ct: ct);
        return analysisCache[examId] = result.IsSuccess ? result.Value : null;
    }

    private static string ExamLabel(ExamType type) => type switch
    {
        ExamType.Midterm => "Vize",
        ExamType.Final => "Final",
        ExamType.Makeup => "Bütünleme",
        _ => type.ToString()
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static ServiceResult<T> NotFound<T>() => ServiceResult<T>.Fail(ServiceErrorType.NotFound, "Kayıt bulunamadı.");
}
