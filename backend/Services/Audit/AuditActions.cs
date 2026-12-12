namespace SelcukSDS.Api.Services.Audit;

public static class AuditActions
{
    public const string UserCreated = "UserCreated";
    public const string AdminManagerCreated = "AdminManagerCreated";
    public const string AdminRoleChanged = "AdminRoleChanged";
    public const string AdminPasswordReset = "AdminPasswordReset";
    public const string SystemSettingChanged = "SystemSettingChanged";
    public const string GradingRuleChanged = "GradingRuleChanged";
    public const string UserUpdated = "UserUpdated";
    public const string UserDeactivated = "UserDeactivated";
    public const string UserActivated = "UserActivated";
    public const string PasswordResetIssued = "PasswordResetIssued";
    public const string PasswordResetRejected = "PasswordResetRejected";
    public const string OrgRoleAssigned = "OrgRoleAssigned";
    public const string OrgRoleRevoked = "OrgRoleRevoked";
    public const string StaffAssigned = "StaffAssigned";
    public const string StaffRevoked = "StaffRevoked";
    public const string TermCreated = "TermCreated";
    public const string TermStatusChanged = "TermStatusChanged";
    public const string DepartmentCreated = "DepartmentCreated";
    public const string DepartmentUpdated = "DepartmentUpdated";
    public const string CatalogCourseCreated = "CatalogCourseCreated";
    public const string CatalogCourseUpdated = "CatalogCourseUpdated";
    public const string OfferingCreated = "OfferingCreated";
    public const string OfferingDeleted = "OfferingDeleted";
    public const string ScoreCorrectedInClosedTerm = "ScoreCorrectedInClosedTerm";
    public const string ScoreChanged = "ScoreChanged";
    public const string ScoreChangeReverted = "ScoreChangeReverted";
    public const string BolognaImportApplied = "BolognaImportApplied";
    public const string OutcomeSetCreated = "OutcomeSetCreated";
    public const string OfferingOutcomeSetUpgraded = "OfferingOutcomeSetUpgraded";
    public const string CatalogCourseDeactivated = "CatalogCourseDeactivated";
    public const string ImprovementSuggestionReviewed = "ImprovementSuggestionReviewed";
    public const string AssessmentPlanChanged = "AssessmentPlanChanged";
    public const string ComponentScoresUpdated = "ComponentScoresUpdated";
    public const string ImprovementActionSaved = "ImprovementActionSaved";
    public const string AnswerKeySaved = "AnswerKeySaved";
    public const string AnswerKeyApproved = "AnswerKeyApproved";
    public const string BookletMappingSaved = "BookletMappingSaved";
    public const string ExamCompleted = "ExamCompleted";
    public const string ExamReportSubmitted = "ExamReportSubmitted";
    public const string ExamReportRevisionRequested = "ExamReportRevisionRequested";
    public const string ExamEvaluationSaved = "ExamEvaluationSaved";
    public const string TermReportSubmitted = "TermReportSubmitted";
    public const string TermReportRevisionRequested = "TermReportRevisionRequested";
    public const string TermEvaluationSaved = "TermEvaluationSaved";
}
