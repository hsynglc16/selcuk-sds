namespace SelcukSDS.Api.Common;

public static class PasswordRules
{
    public const int MinLength = 8;

    /// <summary>Yeni şifre politikasını doğrular. Geçerliyse null, değilse hata mesajı döner.</summary>
    public static string? Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinLength)
        {
            return $"Şifre en az {MinLength} karakter olmalıdır.";
        }

        if (!password.Any(char.IsLetter))
        {
            return "Şifre en az bir harf içermelidir.";
        }

        if (!password.Any(char.IsDigit))
        {
            return "Şifre en az bir rakam içermelidir.";
        }

        return null;
    }
}
