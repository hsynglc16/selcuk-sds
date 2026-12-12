using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Department and term of an offering, needed to evaluate offering-level permissions.</summary>
public sealed record OfferingContext(int OfferingId, int DepartmentId, TermStatus TermStatus)
{
    public AccessTarget ToTarget() => new(DepartmentId, OfferingId, TermStatus);
}

public interface IAccessScopeService
{
    Task<AccessProfile> GetProfileAsync(CancellationToken ct = default);
    Task<bool> CanAsync(Permission permission, AccessTarget target, CancellationToken ct = default);
    Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default);
    Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default);

    /// <summary>Offerings the caller may view (faculty: all; head: own departments; staff: assigned).</summary>
    Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default);

    /// <summary>Report of the exam (or the term report when examId is null) was sent to the department head.</summary>
    Task<bool> IsReportSubmittedAsync(int offeringId, int? examId, CancellationToken ct = default);
}

public sealed class AccessScopeService(AppDbContext db, ICurrentUser currentUser) : IAccessScopeService
{
    private AccessProfile? _profile;

    public Task<bool> IsReportSubmittedAsync(int offeringId, int? examId, CancellationToken ct = default) =>
        db.CourseReports.AsNoTracking().AnyAsync(r =>
            r.OfferingId == offeringId && r.ExamId == examId && r.Status == ReportStatus.Submitted, ct);

    public async Task<AccessProfile> GetProfileAsync(CancellationToken ct = default)
    {
        if (_profile is not null)
        {
            return _profile;
        }

        var userId = currentUser.RequireUserId();

        var roles = await db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.UserId == userId && a.RevokedAt == null)
            .Select(a => new { a.Role, a.DepartmentId })
            .ToListAsync(ct);

        var staff = await db.OfferingStaff.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .Select(s => new { s.OfferingId, s.Role })
            .ToListAsync(ct);

        _profile = new AccessProfile(
            userId,
            roles.Any(r => r.Role == OrgRole.FacultyManagement),
            roles.Where(r => r.Role == OrgRole.DepartmentHead && r.DepartmentId != null)
                .Select(r => r.DepartmentId!.Value)
                .ToHashSet(),
            staff.GroupBy(s => s.OfferingId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Any(x => x.Role == StaffRole.Responsible) ? StaffRole.Responsible : StaffRole.Assistant));

        return _profile;
    }

    public async Task<bool> CanAsync(Permission permission, AccessTarget target, CancellationToken ct = default) =>
        AccessRules.IsAllowed(await GetProfileAsync(ct), permission, target);

    public Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default) =>
        db.CourseOfferings.AsNoTracking()
            .Where(o => o.Id == offeringId)
            .Select(o => new OfferingContext(o.Id, o.Course.DepartmentId, o.Term.Status))
            .FirstOrDefaultAsync(ct);

    public Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default) =>
        db.Exams.AsNoTracking()
            .Where(e => e.Id == examId)
            .Select(e => new OfferingContext(e.OfferingId, e.Offering.Course.DepartmentId, e.Offering.Term.Status))
            .FirstOrDefaultAsync(ct);

    public async Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default)
    {
        var profile = await GetProfileAsync(ct);
        var query = db.CourseOfferings.AsNoTracking();
        if (profile.IsFacultyManagement)
        {
            return query;
        }

        var heads = profile.HeadOfDepartmentIds.ToList();
        var offerings = profile.OfferingRoles.Keys.ToList();
        return query.Where(o => heads.Contains(o.Course.DepartmentId) || offerings.Contains(o.Id));
    }
}
