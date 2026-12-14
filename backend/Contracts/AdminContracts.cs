using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

// ---------- Şifre sıfırlama talepleri ----------

public sealed record PasswordResetRequestDto(
    int Id,
    int UserId,
    string UserFullName,
    string UserEmail,
    string PersonnelId,
    int? HomeDepartmentId,
    DateTime RequestDate,
    PasswordResetStatus Status,
    int? ProcessedByUserId,
    string? ProcessedByFullName,
    DateTime? ProcessedAt);

/// <summary>Onay sonucu: geçici şifre yalnızca bu yanıtta bir kez döner.</summary>
public sealed record PasswordResetApprovalResponse(PasswordResetRequestDto Request, string TemporaryPassword, DateTime ExpiresAt);

// ---------- Kullanıcılar ----------

public sealed record UserDto(
    int Id,
    string PersonnelId,
    string FullName,
    string? Title,
    string Email,
    int? HomeDepartmentId,
    string? HomeDepartmentName,
    bool IsActive,
    bool MustChangePassword,
    DateTime CreatedAt,
    bool IsFacultyManagement,
    IReadOnlyList<int> HeadOfDepartmentIds,
    bool IsHeadCandidate);

public sealed record UserDirectoryItemDto(int Id, string FullName, string? Title, string Email, int? HomeDepartmentId, string? HomeDepartmentName);

public class SaveUserRequest
{
    [Required(ErrorMessage = "Personel ID zorunludur.")]
    [MaxLength(20)]
    [RegularExpression(@"^[0-9A-Za-z]+$", ErrorMessage = "Personel ID yalnızca harf ve rakam içerebilir.")]
    public string PersonnelId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Title { get; set; }

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Kadro bölümü seçilmelidir.")]
    public int HomeDepartmentId { get; set; }
}

/// <summary>Dekanlık: kurumsal hesabı düzenleme. Kadro bölümü isteğe bağlıdır (Dekanlık hesaplarında çoğu zaman yoktur).</summary>
public sealed class UpdateFacultyAccountRequest
{
    [Required(ErrorMessage = "Personel ID zorunludur.")]
    [MaxLength(20)]
    [RegularExpression(@"^[0-9A-Za-z]+$", ErrorMessage = "Personel ID yalnızca harf ve rakam içerebilir.")]
    public string PersonnelId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Title { get; set; }

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kadro bölümü seçilmelidir.")]
    public int? HomeDepartmentId { get; set; }
}

/// <summary>Dekanlık: başkan adayına hesap açma; isteğe bağlı olarak aynı işlemde bölüm başkanı atanır.</summary>
public sealed class CreateHeadAccountRequest : SaveUserRequest
{
    /// <summary>Doluysa hesap bu bölümün başkanı olarak atanır (bölümün aktif başkanı olmamalıdır).</summary>
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir bölüm seçilmelidir.")]
    public int? HeadOfDepartmentId { get; set; }
}

public sealed record CreateUserResponse(UserDto User, string TemporaryPassword, DateTime TemporaryPasswordExpiresAt);

public sealed record TemporaryPasswordResponse(int UserId, string TemporaryPassword, DateTime ExpiresAt);

// ---------- Toplu giriş bilgisi ----------

/// <summary>Bölüm başkanı: seçilen personele tek kullanımlık giriş bilgisi.</summary>
public sealed class SendLoginCredentialsRequest
{
    public List<int>? UserIds { get; set; }
}

/// <summary>Gönderimden önce arayüzün ne olacağını söyleyebilmesi için: e-posta mı, indirilecek liste mi.</summary>
public sealed record CredentialDeliveryDto(bool EmailEnabled, int ValidHours);

public static class LoginCredentialStatus
{
    /// <summary>E-postayla gönderildi.</summary>
    public const string Emailed = "Emailed";

    /// <summary>Şifre bu yanıttaki listede; başkan indirip kişiye iletir.</summary>
    public const string InList = "InList";

    /// <summary>İşlem yapılmadı (pasif hesap, kendi hesabı).</summary>
    public const string Skipped = "Skipped";
}

/// <summary>Kişi başına sonuç. <see cref="TemporaryPassword"/> yalnızca listedekiler için ve yalnızca bu yanıtta bir kez döner.</summary>
public sealed record LoginCredentialResultDto(
    int UserId, string FullName, string Email, string Status, string? Reason, string? TemporaryPassword, DateTime? ExpiresAt);

public sealed record SendLoginCredentialsResponse(
    bool EmailEnabled, int Emailed, int Listed, int Skipped, IReadOnlyList<LoginCredentialResultDto> Results);

// ---------- Notlandırma yönetmeliği ----------

public sealed record LetterGradeRangeDto(string Letter, int Min, int Max);

public sealed record GradingRuleDto(
    int Id,
    string SchemeName,
    int MidtermWeight,
    int FinalWeight,
    int MakeupWeight,
    IReadOnlyList<LetterGradeRangeDto> LetterGradeRanges,
    int PassThreshold = 50,
    int OutcomeSuccessThreshold = 50,
    int Version = 1,
    int? EffectiveFromTermId = null,
    string? EffectiveFromTermLabel = null,
    DateTime? UpdatedAt = null);

public sealed record GradingRuleHistoryDto(
    int Version, DateTime ChangedAt, string? ChangedBy, string? EffectiveFromTermLabel, int AppliedOfferingCount,
    int MidtermWeight, int FinalWeight, int PassThreshold, int OutcomeSuccessThreshold, IReadOnlyList<LetterGradeRangeDto> LetterGradeRanges);

public sealed class UpdateGradingRuleRequest
{
    [MaxLength(100)]
    public string? SchemeName { get; set; }

    [Range(0, 100, ErrorMessage = "Vize ağırlığı 0-100 arasında olmalıdır.")]
    public int MidtermWeight { get; set; }

    [Range(0, 100, ErrorMessage = "Final ağırlığı 0-100 arasında olmalıdır.")]
    public int FinalWeight { get; set; }

    /// <summary>
    /// İsteğe bağlı. Gönderilirse dikkate alınmaz; bütünleme ağırlığı her zaman final ağırlığına eşitlenir.
    /// </summary>
    public int? MakeupWeight { get; set; }

    /// <summary>Gönderilmezse mevcut harf aralıkları korunur.</summary>
    public List<LetterGradeRangeDto>? LetterGradeRanges { get; set; }

    /// <summary>Sınav başarı eşiği (%), 1–100. Gönderilmezse korunur.</summary>
    public int? PassThreshold { get; set; }

    /// <summary>Öğrenme çıktısı başarı eşiği (%), 1–100. Gönderilmezse korunur.</summary>
    public int? OutcomeSuccessThreshold { get; set; }

    /// <summary>
    /// Yürürlük dönemi. Verilirse bu dönem ve sonrasındaki Taslak/Aktif dönemlerin ders planlarına harf aralıkları ve eşikler
    /// uygulanır (bileşen ağırlıkları öğretim elemanına ait olduğu için değişmez). Kapanmış/arşivlenmiş dönemler hiçbir zaman
    /// etkilenmez. Verilmezse yalnızca bundan sonra oluşturulacak ders planları yeni sürümü kullanır.
    /// </summary>
    public int? EffectiveFromTermId { get; set; }
}

// ---------- Optik form ayarları ve şablonları ----------

public sealed record OpticalFormTemplateDto(
    int Id,
    string Name,
    bool IsActive,
    int StudentNoStart,
    int StudentNoEnd,
    int ExamTypeCol,
    int FullNameStart,
    int FullNameEnd,
    int BookletCol,
    int AnswersStart,
    int QuestionCount,
    int AnswersEnd);

public sealed class SaveOpticalFormTemplateRequest
{
    private const int MaxIndex = 2000;
    private const string RangeMessage = "İndis 1 ile 2000 arasında olmalıdır.";

    [Required(ErrorMessage = "Form adı zorunludur.")]
    [MaxLength(150)]
    public string Name { get; set; } = "Yeni Optik Form";

    public bool? IsActive { get; set; }

    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int StudentNoStart { get; set; } = 1;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int StudentNoEnd { get; set; } = 9;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int ExamTypeCol { get; set; } = 10;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int FullNameStart { get; set; } = 11;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int FullNameEnd { get; set; } = 40;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int BookletCol { get; set; } = 41;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int AnswersStart { get; set; } = 42;
    [Range(1, 500, ErrorMessage = "Soru sayısı 1 ile 500 arasında olmalıdır.")] public int QuestionCount { get; set; } = 30;
}

public sealed record OpticalFormSettingsDto(
    int Id,
    string Name,
    bool IsActive,
    int StudentNoStart,
    int StudentNoEnd,
    int ExamTypeCol,
    int FullNameStart,
    int FullNameEnd,
    int BookletCol,
    int AnswersStart,
    int QuestionCount,
    int AnswersEnd,
    int ExamTypeStart,
    int ExamTypeEnd,
    int BookletStart,
    int BookletEnd);

public sealed class UpdateOpticalFormSettingsRequest
{
    private const int MaxIndex = 2000;
    private const string RangeMessage = "İndis 1 ile 2000 arasında olmalıdır.";

    public string? Name { get; set; }
    public bool? IsActive { get; set; }

    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int StudentNoStart { get; set; } = 1;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int StudentNoEnd { get; set; } = 9;
    public int? ExamTypeCol { get; set; }
    public int? ExamTypeStart { get; set; }
    public int? ExamTypeEnd { get; set; }
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int FullNameStart { get; set; } = 11;
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int FullNameEnd { get; set; } = 40;
    public int? BookletCol { get; set; }
    public int? BookletStart { get; set; }
    public int? BookletEnd { get; set; }
    [Range(1, MaxIndex, ErrorMessage = RangeMessage)] public int AnswersStart { get; set; } = 42;
    public int? QuestionCount { get; set; }
}

/// <summary>Result of refreshing Bologna-created accounts' e-mails from the university staff directory.</summary>
public sealed record SyncDirectoryEmailsResultDto(int Updated, int AlreadyCorrect, IReadOnlyList<string> NotFound, IReadOnlyList<string> Conflicts);
