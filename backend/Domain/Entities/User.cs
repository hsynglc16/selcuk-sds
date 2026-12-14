namespace SelcukSDS.Api.Domain.Entities;

public class User
{
    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    /// <summary>Örn. "Dr. Öğr. Üyesi"</summary>
    public string? Title { get; set; }

    /// <summary>Küçük harfe normalize edilmiş e-posta adresi.</summary>
    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Kadro bölümü. Yalnızca hesap yönetimi ve şifre talebinin yönlendirilmesi içindir; veri erişimi vermez.</summary>
    public int? HomeDepartmentId { get; set; }

    public Department? HomeDepartment { get; set; }

    /// <summary>true ise kullanıcı şifresini değiştirmeden hiçbir sayfaya erişemez.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Geçici şifrenin son geçerlilik anı (UTC). Kalıcı şifrede null.</summary>
    public DateTime? TempPasswordExpiresAt { get; set; }

    /// <summary>
    /// Geçici şifre toplu "Giriş bilgisi gönder" ile verildi: yalnızca bir girişte kullanılabilir (diğer geçici
    /// şifreler süre bitene kadar tekrar kullanılabilir).
    /// </summary>
    public bool TempPasswordSingleUse { get; set; }

    /// <summary>Tek kullanımlık geçici şifreyle ilk giriş anı (UTC); doluysa aynı şifreyle bir daha giriş yapılamaz.</summary>
    public DateTime? TempPasswordUsedAt { get; set; }

    /// <summary>
    /// E-posta personel rehberinden alınamadığı için Bologna dönem kurulumunda uydurulan adres. Bu adrese giriş
    /// bilgisi gönderilmez; başkan adresi düzeltince veya rehberden güncellenince temizlenir.
    /// </summary>
    public bool EmailIsPlaceholder { get; set; }

    /// <summary>
    /// Hesap Bologna dönem kurulumunda ders koordinatöründen açıldı. "Rehberden e-posta güncelle" yalnızca bu hesaplara
    /// dokunur; elle açılan hesaplar değişmez.
    /// </summary>
    public bool CreatedFromBologna { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Bilgi İşlem Yöneticisi (Sistem Admini). Yönetici hesapları, yönetici şifreleri ve teknik ayarlar (yapay zekâ anahtarı)
    /// içindir; akademik değerlendirme yetkisi vermez.
    /// </summary>
    public bool IsSystemAdmin { get; set; }

    /// <summary>
    /// Dekanlık Paneli'nden başkan adayı olarak açıldı. Başkanlık rolü henüz verilmemiş olsa da hesap Dekanlık'ın
    /// "Kurumsal Hesaplar" listesinde kalır; Dekanlık geçici şifre verebilir.
    /// </summary>
    public bool IsHeadCandidate { get; set; }

    /// <summary>Kullanıcı ilk giriş tanıtım turunda "Bir daha gösterme"yi işaretledi; tur kendiliğinden açılmaz.</summary>
    public bool OnboardingTourHidden { get; set; }

    /// <summary>Rol, şifre veya hesap durumu değiştiğinde yenilenir; JWT'deki "stamp" ile karşılaştırılır.</summary>
    public string SecurityStamp { get; set; } = SelcukSDS.Api.Common.SecurityStamps.New();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<UserRoleAssignment> RoleAssignments { get; set; } = new List<UserRoleAssignment>();

    public ICollection<OfferingStaff> StaffAssignments { get; set; } = new List<OfferingStaff>();

    public ICollection<PasswordResetRequest> PasswordResetRequests { get; set; } = new List<PasswordResetRequest>();
}
