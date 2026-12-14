namespace SelcukSDS.Api.Services.Access;

/// <summary>One value per row of the permission matrix in the spec (B.3).</summary>
public enum Permission
{
    ManageTerms,
    ManageDepartments,
    AssignDepartmentHead,
    ManageFacultyManagement,
    ManageFacultySettings,
    ManageUsers,
    ProcessPasswordResets,
    ManageCatalogCourses,
    ViewAuditLog,
    CreateOffering,
    AssignResponsible,
    AssignAssistant,
    ViewOffering,
    EditExam,
    CorrectScoreInClosedTerm,
    UpgradeOfferingOutcomeSet,
    EditAssessmentPlan,

    /// <summary>Gönderilen raporu inceleyip revizyon isteme (bölüm başkanlığı / dekanlık).</summary>
    ReviewReports,

    /// <summary>Raporu "Bölüm Başkanlığına Gönder" (yalnızca dersin sorumlu öğretim elemanı).</summary>
    SubmitReport,

    /// <summary>Kurumsal hesapları (Dekanlık, bölüm başkanı, başkan adayı, kadro bölümü olmayan) yönetme: yalnızca Dekanlık Paneli.</summary>
    ManageFacultyAccounts,

    /// <summary>Kurumsal rol sahiplerinin (bölüm başkanı, Dekanlık) şifre sıfırlama talepleri: yalnızca Dekanlık.</summary>
    ProcessInstitutionalPasswordResets
}
