using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Access;

/// <summary>Everything the rules need to know about the caller.</summary>
public sealed record AccessProfile(
    int UserId,
    bool IsFacultyManagement,
    IReadOnlySet<int> HeadOfDepartmentIds,
    IReadOnlyDictionary<int, StaffRole> OfferingRoles);

/// <summary>What the caller wants to act on. Unused parts stay null.</summary>
public sealed record AccessTarget(int? DepartmentId = null, int? OfferingId = null, TermStatus? TermStatus = null);

/// <summary>Pure implementation of the permission matrix (spec B.3). No I/O.</summary>
public static class AccessRules
{
    public static bool IsAllowed(AccessProfile profile, Permission permission, AccessTarget target)
    {
        var faculty = profile.IsFacultyManagement;
        var headOfTarget = target.DepartmentId is int departmentId && profile.HeadOfDepartmentIds.Contains(departmentId);
        StaffRole? staff = target.OfferingId is int offeringId && profile.OfferingRoles.TryGetValue(offeringId, out var role)
            ? role
            : null;
        var termWritable = target.TermStatus is TermStatus.Draft or TermStatus.Active;

        return permission switch
        {
            Permission.ManageTerms or
            Permission.ManageDepartments or
            Permission.AssignDepartmentHead or
            Permission.ManageFacultyManagement or
            Permission.ManageFacultySettings or
            Permission.ManageFacultyAccounts or
            Permission.ProcessInstitutionalPasswordResets => faculty,

            // Bölüm Paneli işleri yalnızca o bölümün başkanınındır; Dekanlık bunlara erişemez.
            Permission.ManageUsers or
            Permission.ProcessPasswordResets or
            Permission.ManageCatalogCourses => headOfTarget,

            Permission.ViewAuditLog => faculty || headOfTarget,
            Permission.ReviewReports => (faculty || headOfTarget) && target.TermStatus is not TermStatus.Archived,
            Permission.SubmitReport => staff == StaffRole.Responsible && target.TermStatus is not TermStatus.Archived,

            Permission.CreateOffering or
            Permission.AssignResponsible => headOfTarget && termWritable,

            // The department head manages the whole team; the responsible manages assistants.
            Permission.AssignAssistant => (headOfTarget || staff == StaffRole.Responsible) && termWritable,

            Permission.ViewOffering => faculty || headOfTarget || staff is not null,

            Permission.EditExam => staff is not null && target.TermStatus == TermStatus.Active,

            Permission.CorrectScoreInClosedTerm => staff == StaffRole.Responsible && target.TermStatus == TermStatus.Closed,

            Permission.UpgradeOfferingOutcomeSet =>
                (faculty || headOfTarget || staff == StaffRole.Responsible) && target.TermStatus == TermStatus.Active,

            Permission.EditAssessmentPlan =>
                (faculty || headOfTarget || staff == StaffRole.Responsible) && termWritable,

            _ => false
        };
    }

    /// <summary>True when the caller would be allowed if the term were Active (→ 409 TERM_LOCKED instead of 403).</summary>
    public static bool IsBlockedOnlyByTerm(AccessProfile profile, Permission permission, AccessTarget target) =>
        target.TermStatus is not null &&
        !IsAllowed(profile, permission, target) &&
        IsAllowed(profile, permission, target with { TermStatus = TermStatus.Active });
}
