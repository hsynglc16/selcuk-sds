using System.Reflection;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class ScopeAuthorizationFilterTests
{
    private sealed class StubAccess(AccessProfile profile, OfferingContext? context, bool reportSubmitted = false) : IAccessScopeService
    {
        public Task<bool> IsReportSubmittedAsync(int offeringId, int? examId, CancellationToken ct = default) => Task.FromResult(reportSubmitted);
        public Task<AccessProfile> GetProfileAsync(CancellationToken ct = default) => Task.FromResult(profile);
        public Task<bool> CanAsync(Permission p, AccessTarget t, CancellationToken ct = default) => Task.FromResult(AccessRules.IsAllowed(profile, p, t));
        public Task<OfferingContext?> GetOfferingContextAsync(int offeringId, CancellationToken ct = default) => Task.FromResult(context);
        public Task<OfferingContext?> GetExamContextAsync(int examId, CancellationToken ct = default) => Task.FromResult(context);
        public Task<IQueryable<CourseOffering>> VisibleOfferingsAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    private const int Dept = 1;
    private const int Off = 10;

    private static AccessProfile Outsider() => new(1, false, new HashSet<int>(), new Dictionary<int, StaffRole>());

    /// <summary>Dekanlık + bölüm başkanı + sorumlu: her yazma iznine Aktif dönemde sahip olan kullanıcı.</summary>
    private static AccessProfile Everything() =>
        new(1, true, new HashSet<int> { Dept }, new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible });

    public static IEnumerable<object[]> Actions() =>
        FilterHarness.ScopedActions().Select(m => new object[] { m.DeclaringType!.Name, m.Name });

    private static MethodInfo Find(string controller, string action) =>
        FilterHarness.ScopedActions().Single(m => m.DeclaringType!.Name == controller && m.Name == action);

    [Fact]
    public void Sweep_finds_exam_and_offering_endpoints()
    {
        var names = FilterHarness.ScopedActions().Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToList();
        Assert.Contains("ExamController.UploadFiles", names);
        Assert.Contains("OfferingsController.AddAssistant", names);
        Assert.True(names.Count >= 25, $"Beklenenden az kapsamlı uç bulundu: {names.Count}");
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task Unassigned_user_gets_404_on_every_scoped_endpoint(string controller, string action)
    {
        var access = new StubAccess(Outsider(), new OfferingContext(Off, Dept, TermStatus.Active));
        var result = await FilterHarness.RunAsync(access, Find(controller, action), 1);
        Assert.Equal(404, FilterHarness.StatusOf(result));
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task Archived_term_rejects_every_write_with_TERM_LOCKED(string controller, string action)
    {
        var method = Find(controller, action);
        var access = new StubAccess(Everything(), new OfferingContext(Off, Dept, TermStatus.Archived));
        var result = await FilterHarness.RunAsync(access, method, 1);

        if (FilterHarness.HttpMethodOf(method) is "GET" or "HEAD")
        {
            Assert.Null(result);
        }
        else
        {
            Assert.Equal(409, FilterHarness.StatusOf(result));
            Assert.Equal("TERM_LOCKED", FilterHarness.CodeOf(result));
        }
    }

    [Fact]
    public async Task Missing_record_returns_404()
    {
        var access = new StubAccess(Everything(), context: null);
        var result = await FilterHarness.RunAsync(access, Find("ExamController", "Get"), 1);
        Assert.Equal(404, FilterHarness.StatusOf(result));
    }

    [Fact]
    public async Task Viewer_without_staff_role_gets_403_on_write()
    {
        var headOnly = new AccessProfile(1, false, new HashSet<int> { Dept }, new Dictionary<int, StaffRole>());
        var access = new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Active));

        // Taslak sınav verisi bölüm başkanına kapalıdır (madde 11); gönderildikten sonra okunabilir.
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(access, Find("ExamController", "Get"), 1)));
        var submitted = new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Active), reportSubmitted: true);
        Assert.Null(await FilterHarness.RunAsync(submitted, Find("ExamController", "Get"), 1));
        var write = await FilterHarness.RunAsync(access, Find("ExamController", "UploadFiles"), 1);
        Assert.Equal(403, FilterHarness.StatusOf(write));
        Assert.Equal("FORBIDDEN_SCOPE", FilterHarness.CodeOf(write));
    }

    [Fact]
    public async Task Upgrade_outcome_set_uses_its_own_permission_not_EditExam()
    {
        var upgrade = Find("OfferingsController", "UpgradeOutcomeSet");

        // Department head without a staff role: EditExam would deny, UpgradeOfferingOutcomeSet allows.
        var headOnly = new AccessProfile(1, false, new HashSet<int> { Dept }, new Dictionary<int, StaffRole>());
        Assert.Null(await FilterHarness.RunAsync(new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Active)), upgrade, 1));

        var assistant = new AccessProfile(1, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Assistant });
        var denied = await FilterHarness.RunAsync(new StubAccess(assistant, new OfferingContext(Off, Dept, TermStatus.Active)), upgrade, 1);
        Assert.Equal(403, FilterHarness.StatusOf(denied));
        Assert.Equal("FORBIDDEN_SCOPE", FilterHarness.CodeOf(denied));

        var responsible = new AccessProfile(1, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible });
        var closed = await FilterHarness.RunAsync(new StubAccess(responsible, new OfferingContext(Off, Dept, TermStatus.Closed)), upgrade, 1);
        Assert.Equal(409, FilterHarness.StatusOf(closed));
        Assert.Equal("TERM_LOCKED", FilterHarness.CodeOf(closed));
    }

    [Theory]
    [InlineData("AddAssistant")]
    [InlineData("RemoveAssistant")]
    [InlineData("AddResponsible")]
    [InlineData("RemoveResponsible")]
    public async Task Department_head_manages_the_whole_team_but_assistant_assigns_nobody(string action)
    {
        var method = Find("OfferingsController", action);
        var headOnly = new AccessProfile(1, false, new HashSet<int> { Dept }, new Dictionary<int, StaffRole>());
        Assert.Null(await FilterHarness.RunAsync(new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Active)), method, 1));
        Assert.Null(await FilterHarness.RunAsync(new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Draft)), method, 1));

        var assistant = new AccessProfile(1, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Assistant });
        var denied = await FilterHarness.RunAsync(new StubAccess(assistant, new OfferingContext(Off, Dept, TermStatus.Active)), method, 1);
        Assert.Equal(403, FilterHarness.StatusOf(denied));

        var closed = await FilterHarness.RunAsync(new StubAccess(headOnly, new OfferingContext(Off, Dept, TermStatus.Closed)), method, 1);
        Assert.Equal(409, FilterHarness.StatusOf(closed));
        Assert.Equal("TERM_LOCKED", FilterHarness.CodeOf(closed));
    }

    private static AccessProfile HeadOnly() => new(2, false, new HashSet<int> { Dept }, new Dictionary<int, StaffRole>());

    private static AccessProfile Assistant() => new(3, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Assistant });

    private static AccessProfile ResponsibleInstructor() => new(4, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [Off] = StaffRole.Responsible });

    [Theory]
    [InlineData("ExamController", "GetAnalysis")]
    [InlineData("ReportsController", "Exam")]
    [InlineData("ReportsController", "Term")]
    [InlineData("AssessmentPlanController", "Evaluate")]
    public async Task Department_head_cannot_read_draft_reports_but_can_after_submission(string controller, string action)
    {
        var context = new OfferingContext(Off, Dept, TermStatus.Active);
        var method = Find(controller, action);

        var draft = await FilterHarness.RunAsync(new StubAccess(HeadOnly(), context, reportSubmitted: false), method, Off);
        Assert.Equal(403, FilterHarness.StatusOf(draft));
        Assert.Equal("REPORT_NOT_SUBMITTED", FilterHarness.CodeOf(draft));

        Assert.Null(await FilterHarness.RunAsync(new StubAccess(HeadOnly(), context, reportSubmitted: true), method, Off));
        Assert.Null(await FilterHarness.RunAsync(new StubAccess(Assistant(), context, reportSubmitted: false), method, Off));
    }

    [Fact]
    public async Task Only_reviewers_can_request_revision_and_only_responsible_can_submit()
    {
        var context = new OfferingContext(Off, Dept, TermStatus.Active);
        var revision = Find("CourseReportsController", "RevisionExam");
        var submit = Find("CourseReportsController", "SubmitExam");

        Assert.Null(await FilterHarness.RunAsync(new StubAccess(HeadOnly(), context), revision, Off));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(new StubAccess(Assistant(), context), revision, Off)));
        Assert.Null(await FilterHarness.RunAsync(new StubAccess(ResponsibleInstructor(), context), submit, Off));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(new StubAccess(Assistant(), context), submit, Off)));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(new StubAccess(HeadOnly(), context), submit, Off)));
    }
}
