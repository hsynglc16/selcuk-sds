using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace SelcukSDS.Api.Services.Email;

/// <summary>
/// SMTP settings, read only from environment variables (Smtp__Host, Smtp__Port, Smtp__Username, Smtp__Password,
/// Smtp__From, Smtp__FromName, Smtp__EnableSsl, Smtp__LoginUrl). Nothing is stored in the repository.
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string FromName { get; set; } = "Sınav Değerlendirme Sistemi";
    public bool EnableSsl { get; set; } = true;

    /// <summary>Optional address of the login page, written into the e-mail.</summary>
    public string? LoginUrl { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>SMTP status for the Sistem Admini screen; never carries the user name or password.</summary>
public sealed record SmtpStatus(bool Configured, string? Host, int Port, string? From, bool EnableSsl, bool LoginUrlSet);

public interface IEmailSender
{
    bool IsConfigured { get; }

    SmtpStatus Status { get; }

    /// <summary>Optional login page address for messages.</summary>
    string? LoginUrl { get; }

    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    private readonly SmtpOptions _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public string? LoginUrl => string.IsNullOrWhiteSpace(_options.LoginUrl) ? null : _options.LoginUrl.Trim();

    public SmtpStatus Status => new(
        _options.IsConfigured, _options.Host, _options.Port, _options.From, _options.EnableSsl, LoginUrl is not null);

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("SMTP yapılandırılmamış.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_options.From!, _options.FromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(to));

        using var client = new SmtpClient(_options.Host!, _options.Port) { EnableSsl = _options.EnableSsl, Timeout = 20_000 };
        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            client.Credentials = new NetworkCredential(_options.Username, _options.Password);
        }

        await client.SendMailAsync(message, ct);
    }
}
