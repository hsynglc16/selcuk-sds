using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Bologna;

public sealed record NewOutcome(string? Code, string Description);

public interface IOutcomeSetService
{
    /// <summary>Adds a new version (not saved), moves Draft-term offerings to it and records the audit row.</summary>
    Task<LearningOutcomeSet> CreateSetAsync(
        Course course, OutcomeSetSource source, IReadOnlyList<NewOutcome> outcomes, string? note, int? importBatchId, CancellationToken ct);

    /// <summary>Moves an Active-term offering to the latest version and clears its exam mappings. Saves.</summary>
    Task<ServiceResult<OfferingOutcomeSetDto>> UpgradeOfferingAsync(int offeringId, CancellationToken ct);
}

public sealed class OutcomeSetService(AppDbContext db, IAuditLogger audit, ICurrentUser currentUser) : IOutcomeSetService
{
    public async Task<LearningOutcomeSet> CreateSetAsync(
        Course course, OutcomeSetSource source, IReadOnlyList<NewOutcome> outcomes, string? note, int? importBatchId, CancellationToken ct)
    {
        var lastVersion = await db.LearningOutcomeSets.Where(s => s.CourseId == course.Id).MaxAsync(s => (int?)s.VersionNo, ct) ?? 0;
        // Sets added earlier in the same unit of work (not yet saved) also count.
        lastVersion = Math.Max(lastVersion, db.LearningOutcomeSets.Local.Where(s => s.CourseId == course.Id).Select(s => s.VersionNo).DefaultIfEmpty(0).Max());

        var set = new LearningOutcomeSet
        {
            Course = course,
            CourseId = course.Id,
            VersionNo = lastVersion + 1,
            Source = source,
            ImportBatchId = importBatchId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = DateTime.UtcNow,
            CreatedById = currentUser.UserId,
            Outcomes = outcomes.Select((o, i) => new LearningOutcome
            {
                OrderNo = i + 1,
                Code = string.IsNullOrWhiteSpace(o.Code) ? $"DÖÇ{i + 1}" : o.Code.Trim(),
                Description = o.Description.Trim()
            }).ToList()
        };
        db.LearningOutcomeSets.Add(set);

        var draftOfferings = await db.CourseOfferings
            .Where(o => o.CourseId == course.Id && o.Term.Status == TermStatus.Draft)
            .ToListAsync(ct);
        foreach (var offering in draftOfferings)
        {
            offering.LearningOutcomeSet = set;
        }

        audit.Record(AuditActions.OutcomeSetCreated, nameof(Course), course.Id,
            newValues: new { set.VersionNo, Source = source.ToString(), OutcomeCount = set.Outcomes.Count, MovedDraftOfferingIds = draftOfferings.Select(o => o.Id).ToList() },
            departmentId: course.DepartmentId);
        return set;
    }

    public async Task<ServiceResult<OfferingOutcomeSetDto>> UpgradeOfferingAsync(int offeringId, CancellationToken ct)
    {
        var offering = await db.CourseOfferings
            .Include(o => o.Course)
            .Include(o => o.Term)
            .Include(o => o.LearningOutcomeSet)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return ServiceResult<OfferingOutcomeSetDto>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        if (offering.Term.Status != TermStatus.Active)
        {
            return ServiceResult<OfferingOutcomeSetDto>.Fail(ServiceErrorType.Conflict, "Dönemin durumu bu işleme izin vermiyor.", ErrorCodes.TermLocked);
        }

        var latest = await db.LearningOutcomeSets
            .Where(s => s.CourseId == offering.CourseId)
            .OrderByDescending(s => s.VersionNo)
            .FirstOrDefaultAsync(ct);
        if (latest is null || latest.Id == offering.LearningOutcomeSetId)
        {
            return ServiceResult<OfferingOutcomeSetDto>.Fail(ServiceErrorType.Conflict, "Daha yeni bir öğrenme çıktısı sürümü yok.", ErrorCodes.NoNewerOutcomeSet);
        }

        var examIds = await db.Exams.Where(e => e.OfferingId == offeringId).Select(e => e.Id).ToListAsync(ct);
        var mappings = await db.ExamOutcomeMappings.Where(m => examIds.Contains(m.ExamId)).ToListAsync(ct);
        var oldVersion = offering.LearningOutcomeSet?.VersionNo;

        audit.Record(AuditActions.OfferingOutcomeSetUpgraded, nameof(CourseOffering), offering.Id,
            oldValues: new
            {
                VersionNo = oldVersion,
                Mappings = mappings.Select(m => new { m.ExamId, m.LearningOutcomeId, m.MappedQuestionNumbersJson }).ToList()
            },
            newValues: new { latest.VersionNo },
            departmentId: offering.Course.DepartmentId);

        db.ExamOutcomeMappings.RemoveRange(mappings);
        offering.LearningOutcomeSetId = latest.Id;
        await db.SaveChangesAsync(ct);

        return ServiceResult<OfferingOutcomeSetDto>.Ok(new OfferingOutcomeSetDto(offering.Id, latest.Id, latest.VersionNo, latest.VersionNo));
    }
}
