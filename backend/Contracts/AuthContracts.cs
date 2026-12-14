using System.ComponentModel.DataAnnotations;

namespace SelcukSDS.Api.Contracts;

public sealed class LoginRequest
{
    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur.")]
    public string Password { get; set; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required(ErrorMessage = "Mevcut şifre zorunludur.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yeni şifre zorunludur.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yeni şifre tekrarı zorunludur.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Yeni şifreler eşleşmiyor.")]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}

/// <summary>Zorunlu şifre değişimi: mevcut (geçici) şifre sorulmaz.</summary>
public sealed class SetInitialPasswordRequest
{
    [Required(ErrorMessage = "Yeni şifre zorunludur.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yeni şifre tekrarı zorunludur.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Yeni şifreler eşleşmiyor.")]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    public string Email { get; set; } = string.Empty;
}

public sealed record UserInfoDto(
    int Id,
    string PersonnelId,
    string FullName,
    string Email,
    string? Title,
    int? HomeDepartmentId,
    string? HomeDepartmentName,
    bool MustChangePassword,
    bool IsFacultyManagement,
    bool IsSystemAdmin = false,
    bool OnboardingTourHidden = false);

/// <summary>İlk giriş turu tercihi: true ise tur bir daha kendiliğinden açılmaz.</summary>
public sealed class UpdateOnboardingTourRequest
{
    public bool Hidden { get; set; }
}

public sealed record LoginResponse(
    string Token,
    DateTime ExpiresAt,
    bool MustChangePassword,
    UserInfoDto User);

public sealed record MessageResponse(string Message);
