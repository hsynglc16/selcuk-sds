using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Tests;

public class AccessRulesTests
{
    private const int Bm = 1;
    private const int Eem = 2;
    private const int Off = 10;

    private static readonly IReadOnlyDictionary<string, AccessProfile> Profiles = new Dictionary<string, AccessProfile>
    {
        ["dean"] = new(1, true, new HashSet<int>(), new Dictionary<int, StaffRole>()),
        ["headBm"] = new(2, false, new HashSet<int> { Bm }, new Dictionary<int, StaffRole>()),
        ["resp"] = new(3, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible }),
        ["asst"] = new(4, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Assistant }),
        ["headAndResp"] = new(5, false, new HashSet<int> { Bm }, new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible }),
        ["outsider"] = new(6, false, new HashSet<int>(), new Dictionary<int, StaffRole>()),
        ["deanAndHeadBm"] = new(7, true, new HashSet<int> { Bm }, new Dictionary<int, StaffRole>()),
    };

    [Theory]
    // Faculty-only permissions
    [InlineData("dean", Permission.ManageTerms, true)]
    [InlineData("headBm", Permission.ManageTerms, false)]
    [InlineData("resp", Permission.ManageDepartments, false)]
    [InlineData("dean", Permission.AssignDepartmentHead, true)]
    [InlineData("headBm", Permission.AssignDepartmentHead, false)]
    [InlineData("dean", Permission.ManageFacultyManagement, true)]
    [InlineData("dean", Permission.ManageFacultySettings, true)]
    [InlineData("headBm", Permission.ManageFacultySettings, false)]
    [InlineData("asst", Permission.ManageFacultySettings, false)]
    [InlineData("dean", Permission.ManageFacultyAccounts, true)]
    [InlineData("headBm", Permission.ManageFacultyAccounts, false)]
    [InlineData("dean", Permission.ProcessInstitutionalPasswordResets, true)]
    [InlineData("headBm", Permission.ProcessInstitutionalPasswordResets, false)]
    // Department-scoped permissions (target = BM): Bölüm Paneli işleri yalnızca bölüm başkanınındır.
    [InlineData("dean", Permission.ManageUsers, false)]
    [InlineData("dean", Permission.ProcessPasswordResets, false)]
    [InlineData("dean", Permission.ManageCatalogCourses, false)]
    [InlineData("deanAndHeadBm", Permission.ManageUsers, true)]
    [InlineData("deanAndHeadBm", Permission.ManageCatalogCourses, true)]
    [InlineData("dean", Permission.ViewAuditLog, true)]
    [InlineData("headBm", Permission.ManageUsers, true)]
    [InlineData("resp", Permission.ManageUsers, false)]
    [InlineData("headBm", Permission.ProcessPasswordResets, true)]
    [InlineData("asst", Permission.ProcessPasswordResets, false)]
    [InlineData("headBm", Permission.ManageCatalogCourses, true)]
    [InlineData("headBm", Permission.ViewAuditLog, true)]
    [InlineData("outsider", Permission.ViewAuditLog, false)]
    public void Organisational_permissions_follow_matrix(string who, Permission permission, bool expected)
    {
        var target = new AccessTarget(DepartmentId: Bm);
        Assert.Equal(expected, AccessRules.IsAllowed(Profiles[who], permission, target));
    }

    [Fact]
    public void DepartmentHead_has_no_rights_on_other_department()
    {
        var target = new AccessTarget(DepartmentId: Eem, OfferingId: 99, TermStatus: TermStatus.Active);
        var head = Profiles["headBm"];
        Assert.False(AccessRules.IsAllowed(head, Permission.ManageUsers, target));
        Assert.False(AccessRules.IsAllowed(head, Permission.ViewOffering, target));
        Assert.False(AccessRules.IsAllowed(head, Permission.AssignResponsible, target));
    }

    [Theory]
    [InlineData("resp", Permission.SubmitReport, TermStatus.Active, true)]
    [InlineData("resp", Permission.SubmitReport, TermStatus.Archived, false)]
    [InlineData("asst", Permission.SubmitReport, TermStatus.Active, false)]
    [InlineData("headBm", Permission.SubmitReport, TermStatus.Active, false)]
    [InlineData("dean", Permission.SubmitReport, TermStatus.Active, false)]
    [InlineData("dean", Permission.ViewOffering, TermStatus.Active, true)]
    [InlineData("headBm", Permission.ViewOffering, TermStatus.Archived, true)]
    [InlineData("asst", Permission.ViewOffering, TermStatus.Archived, true)]
    [InlineData("outsider", Permission.ViewOffering, TermStatus.Active, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("asst", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("dean", Permission.EditExam, TermStatus.Active, false)]
    [InlineData("headBm", Permission.EditExam, TermStatus.Active, false)]
    [InlineData("headAndResp", Permission.EditExam, TermStatus.Active, true)]
    [InlineData("resp", Permission.EditExam, TermStatus.Draft, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Closed, false)]
    [InlineData("resp", Permission.EditExam, TermStatus.Archived, false)]
    [InlineData("resp", Permission.CorrectScoreInClosedTerm, TermStatus.Closed, true)]
    [InlineData("asst", Permission.CorrectScoreInClosedTerm, TermStatus.Closed, false)]
    [InlineData("resp", Permission.CorrectScoreInClosedTerm, TermStatus.Archived, false)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Active, true)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Draft, true)]
    [InlineData("asst", Permission.AssignAssistant, TermStatus.Active, false)]
    [InlineData("headBm", Permission.AssignAssistant, TermStatus.Active, true)]
    [InlineData("headBm", Permission.AssignAssistant, TermStatus.Draft, true)]
    [InlineData("dean", Permission.AssignAssistant, TermStatus.Active, false)]
    [InlineData("headBm", Permission.AssignAssistant, TermStatus.Closed, false)]
    [InlineData("dean", Permission.AssignAssistant, TermStatus.Archived, false)]
    [InlineData("outsider", Permission.AssignAssistant, TermStatus.Active, false)]
    [InlineData("resp", Permission.AssignAssistant, TermStatus.Closed, false)]
    [InlineData("headBm", Permission.AssignResponsible, TermStatus.Active, true)]
    [InlineData("dean", Permission.AssignResponsible, TermStatus.Draft, false)]
    [InlineData("dean", Permission.CreateOffering, TermStatus.Active, false)]
    [InlineData("deanAndHeadBm", Permission.CreateOffering, TermStatus.Active, true)]
    [InlineData("resp", Permission.AssignResponsible, TermStatus.Active, false)]
    [InlineData("headBm", Permission.AssignResponsible, TermStatus.Archived, false)]
    [InlineData("headBm", Permission.CreateOffering, TermStatus.Active, true)]
    [InlineData("headBm", Permission.CreateOffering, TermStatus.Closed, false)]
    public void Offering_permissions_follow_matrix_and_term_status(string who, Permission permission, TermStatus status, bool expected)
    {
        var target = new AccessTarget(DepartmentId: Bm, OfferingId: Off, TermStatus: status);
        Assert.Equal(expected, AccessRules.IsAllowed(Profiles[who], permission, target));
    }

    [Fact]
    public void IsBlockedOnlyByTerm_distinguishes_term_lock_from_missing_role()
    {
        var archived = new AccessTarget(Bm, Off, TermStatus.Archived);
        Assert.True(AccessRules.IsBlockedOnlyByTerm(Profiles["resp"], Permission.EditExam, archived));
        Assert.False(AccessRules.IsBlockedOnlyByTerm(Profiles["outsider"], Permission.EditExam, archived));
        Assert.False(AccessRules.IsBlockedOnlyByTerm(Profiles["resp"], Permission.EditExam, archived with { TermStatus = TermStatus.Active }));
    }

    [Theory]
    [InlineData(TermStatus.Active, true)]
    [InlineData(TermStatus.Draft, false)]
    [InlineData(TermStatus.Closed, false)]
    public void Upgrade_outcome_set_is_responsible_head_or_faculty_and_active_only(TermStatus status, bool expected)
    {
        var responsible = new AccessProfile(1, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [5] = StaffRole.Responsible });
        var assistant = new AccessProfile(2, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [5] = StaffRole.Assistant });
        var head = new AccessProfile(3, false, new HashSet<int> { 1 }, new Dictionary<int, StaffRole>());
        var target = new AccessTarget(DepartmentId: 1, OfferingId: 5, TermStatus: status);

        Assert.Equal(expected, AccessRules.IsAllowed(responsible, Permission.UpgradeOfferingOutcomeSet, target));
        Assert.Equal(expected, AccessRules.IsAllowed(head, Permission.UpgradeOfferingOutcomeSet, target));
        Assert.False(AccessRules.IsAllowed(assistant, Permission.UpgradeOfferingOutcomeSet, target));
    }
}
