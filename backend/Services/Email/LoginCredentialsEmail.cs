using System.Globalization;
using System.Text;

namespace SelcukSDS.Api.Services.Email;

/// <summary>
/// The e-mail that carries a single-use password (Bölüm Paneli → Kullanıcılar → "Giriş bilgisi gönder").
/// Plain text, so it reads the same in every mail client. The password line starts with <see cref="PasswordLabel"/>.
/// </summary>
public static class LoginCredentialsEmail
{
    public const string Subject = "Sınav Değerlendirme Sistemi – Giriş Bilgileriniz";
    public const string PasswordLabel = "Tek kullanımlık şifre: ";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <param name="recipientName">Unvan and full name, e.g. "Dr. Öğr. Üyesi Ayşe Yılmaz".</param>
    /// <param name="expiresLocal">End of validity in Turkey time.</param>
    /// <param name="loginUrl">Login page address; the line is left out when not configured.</param>
    public static string Body(string recipientName, string email, string password, DateTime expiresLocal, string? loginUrl)
    {
        var body = new StringBuilder()
            .AppendLine($"Sayın {recipientName},")
            .AppendLine()
            .AppendLine("Selçuk Üniversitesi Sınav Değerlendirme Sistemi (SDS) hesabınız için bölüm başkanınız size yeni giriş")
            .AppendLine("bilgisi oluşturdu. Bilgileriniz aşağıdadır.")
            .AppendLine()
            .AppendLine("GİRİŞ BİLGİLERİ")
            .AppendLine($"Kullanıcı adı (e-posta): {email}")
            .AppendLine($"{PasswordLabel}{password}")
            .AppendLine($"Son geçerlilik: {expiresLocal.ToString("dd.MM.yyyy HH:mm", Tr)} (Türkiye saati)");
        if (!string.IsNullOrWhiteSpace(loginUrl))
        {
            body.AppendLine($"Giriş sayfası: {loginUrl}");
        }

        return body
            .AppendLine()
            .AppendLine("NASIL GİRİŞ YAPILIR?")
            .AppendLine(string.IsNullOrWhiteSpace(loginUrl)
                ? "1. Sınav Değerlendirme Sistemi'nin giriş sayfasını açın."
                : "1. Yukarıdaki giriş sayfasını açın.")
            .AppendLine("2. E-posta adresinizi ve tek kullanımlık şifreyi girin.")
            .AppendLine("3. Sistem sizden kendi şifrenizi belirlemenizi ister; mevcut şifre sorulmaz.")
            .AppendLine("4. Bundan sonra yeni şifrenizle giriş yaparsınız.")
            .AppendLine()
            .AppendLine("ÖNEMLİ")
            .AppendLine("- Şifre yalnızca bir girişte ve yukarıdaki tarihe kadar geçerlidir. Süre dolarsa bölüm başkanınızdan")
            .AppendLine("  yeni giriş bilgisi isteyin.")
            .AppendLine("- Önceki şifreniz artık geçerli değildir.")
            .AppendLine("- Şifrenizi kimseyle paylaşmayın; sistem yöneticileri şifrenizi hiçbir zaman sormaz.")
            .AppendLine("- Bu e-postayı beklemiyorsanız bölüm başkanınıza bildirin.")
            .AppendLine()
            .AppendLine("Saygılarımızla,")
            .AppendLine("Selçuk Üniversitesi Sınav Değerlendirme Sistemi")
            .AppendLine()
            .AppendLine("Bu e-posta otomatik olarak gönderilmiştir, lütfen yanıtlamayın.")
            .ToString();
    }
}
