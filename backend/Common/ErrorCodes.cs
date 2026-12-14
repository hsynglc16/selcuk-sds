namespace SelcukSDS.Api.Common;

/// <summary>ProblemDetails "code" uzantısında dönen makine-okur hata kodları.</summary>
public static class ErrorCodes
{
    public const string ReportNotSubmitted = "REPORT_NOT_SUBMITTED";
    public const string ForbiddenScope = "FORBIDDEN_SCOPE";
    public const string TermLocked = "TERM_LOCKED";
    public const string TempPasswordExpired = "TEMP_PASSWORD_EXPIRED";
    public const string TempPasswordUsed = "TEMP_PASSWORD_USED";
    public const string ReasonRequired = "REASON_REQUIRED";
    public const string SessionStale = "SESSION_STALE";
    public const string UserInactive = "USER_INACTIVE";
    public const string PasswordChangeRequired = "PASSWORD_CHANGE_REQUIRED";
    public const string BolognaProgramMissing = "BOLOGNA_PROGRAM_MISSING";
    public const string BolognaUnavailable = "BOLOGNA_UNAVAILABLE";
    public const string BolognaParseFailed = "BOLOGNA_PARSE_FAILED";
    public const string ImportInProgress = "IMPORT_IN_PROGRESS";
    public const string ImportAlreadyApplied = "IMPORT_ALREADY_APPLIED";
    public const string ImportDetailsPending = "IMPORT_DETAILS_PENDING";
    public const string NoNewerOutcomeSet = "NO_NEWER_OUTCOME_SET";
    public const string AiNotConfigured = "AI_NOT_CONFIGURED";
    public const string AiUpstreamFailed = "AI_UPSTREAM_FAILED";
    public const string AiInvalidResponse = "AI_INVALID_RESPONSE";
}
