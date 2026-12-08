global using MatchType = SelcukSDS.Api.Domain.MatchType;

namespace SelcukSDS.Api.Domain;

public enum PasswordResetStatus
{
    Pending,
    Approved,
    Rejected
}

public enum ExamType
{
    /// <summary>Vize</summary>
    Midterm,

    /// <summary>Final</summary>
    Final,

    /// <summary>Bütünleme</summary>
    Makeup
}

public enum EvaluationType
{
    MultipleChoice,
    OpenEnded
}

public enum MatchType
{
    Exact,
    Fuzzy,
    Manual,
    Unmatched
}

public enum OrgRole
{
    FacultyManagement,
    DepartmentHead
}

public enum StaffRole
{
    Responsible,
    Assistant
}

public enum TermSeason
{
    Fall,
    Spring,
    Summer
}

public enum TermStatus
{
    Draft,
    Active,
    Closed,
    Archived
}
