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
    OpenEnded,

    /// <summary>Karma: çoktan seçmeli sorular optikten, açık uçlu (klasik) sorular soru soru puan girişiyle değerlendirilir.</summary>
    Mixed
}

public enum MatchType
{
    Exact,
    Fuzzy,
    Manual,
    Unmatched,

    /// <summary>Suspicious (fuzzy) proposal awaiting user approval; excluded from scoring until confirmed.</summary>
    FuzzyPending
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
