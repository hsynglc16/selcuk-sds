namespace SelcukSDS.Api.Common;

/// <summary>JWT içinde kullanılan kısa claim adları (inbound claim eşlemesi kapalıdır).</summary>
public static class AppClaimTypes
{
    public const string UserId = "sub";
    public const string Name = "name";
    public const string Email = "email";
    public const string PersonnelId = "personnel_id";
    public const string MustChangePassword = "must_change_password";
    public const string SecurityStamp = "stamp";

    /// <summary>"true" ise kullanıcı Dekanlık rolündedir.</summary>
    public const string FacultyManagement = "fm";

    /// <summary>"true" ise kullanıcı Bilgi İşlem Yöneticisidir (Sistem Admini).</summary>
    public const string SystemAdmin = "sa";
}

public static class Policies
{
    /// <summary>Yalnızca Dekanlık: dönem, bölüm, kurumsal rol ve fakülte ayarları.</summary>
    public const string FacultyManagement = "FacultyManagement";

    /// <summary>Yalnızca Sistem Admini: yönetici hesapları, yönetici şifre sıfırlama ve teknik ayarlar.</summary>
    public const string SystemAdmin = "SystemAdmin";

    /// <summary>Dekanlık veya Sistem Admini (hata kayıtları gibi teknik izleme ekranları).</summary>
    public const string FacultyManagementOrSystemAdmin = "FacultyManagementOrSystemAdmin";
}
