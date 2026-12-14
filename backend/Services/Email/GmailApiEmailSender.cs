using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace SelcukSDS.Api.Services.Email;

/// <summary>
/// Gmail API over HTTPS (port 443) for hosts that block outbound SMTP ports (Render free plan). An OAuth client of the
/// sending Google account and a refresh token with the gmail.send scope come only from configuration
/// (Gmail__ClientId, Gmail__ClientSecret, Gmail__RefreshToken; env var / user-secrets).
/// </summary>
public sealed class GmailApiOptions
{
    public const string SectionName = "Gmail";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? RefreshToken { get; set; }

    /// <summary>The Google account that granted the token. Falls back to Smtp__From.</summary>
    public string? SenderEmail { get; set; }

    public string TokenUrl { get; set; } = "https://oauth2.googleapis.com/token";
    public string SendUrl { get; set; } = "https://gmail.googleapis.com/gmail/v1/users/me/messages/send";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(RefreshToken);
}

public sealed class GmailApiEmailSender(
    HttpClient http, IOptions<GmailApiOptions> gmail, IOptions<SmtpOptions> smtp, IMemoryCache cache) : IEmailSender
{
    public const string StatusHost = "gmail.googleapis.com (Gmail API, HTTPS)";
    private const string TokenCacheKey = "gmail-api:access-token";

    private readonly GmailApiOptions _gmail = gmail.Value;
    private readonly SmtpOptions _smtp = smtp.Value;

    private string? SenderEmail => string.IsNullOrWhiteSpace(_gmail.SenderEmail) ? _smtp.From : _gmail.SenderEmail.Trim();

    public bool IsConfigured => _gmail.IsConfigured && !string.IsNullOrWhiteSpace(SenderEmail);

    public string? LoginUrl => string.IsNullOrWhiteSpace(_smtp.LoginUrl) ? null : _smtp.LoginUrl.Trim();

    public SmtpStatus Status => new(IsConfigured, StatusHost, 443, SenderEmail, true, LoginUrl is not null);

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Gmail API yapılandırılmamış (Gmail__ClientId, Gmail__ClientSecret, Gmail__RefreshToken).");
        }

        var token = await AccessTokenAsync(ct);
        var raw = Base64Url(Encoding.UTF8.GetBytes(BuildMessage(_smtp.FromName, SenderEmail!, to, subject, body)));

        using var request = new HttpRequestMessage(HttpMethod.Post, _gmail.SendUrl)
        {
            Content = JsonContent.Create(new JsonObject { ["raw"] = raw })
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) cache.Remove(TokenCacheKey);
            throw new HttpRequestException($"Gmail e-postayı kabul etmedi ({(int)response.StatusCode}){ErrorText(await response.Content.ReadAsStringAsync(ct))}");
        }
    }

    /// <summary>Short-lived access token from the refresh token, cached until shortly before it expires.</summary>
    private async Task<string> AccessTokenAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(TokenCacheKey, out string? cached) && cached is not null) return cached;

        using var response = await http.PostAsync(_gmail.TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = _gmail.ClientId!,
            ["client_secret"] = _gmail.ClientSecret!,
            ["refresh_token"] = _gmail.RefreshToken!,
            ["grant_type"] = "refresh_token"
        }), ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            // e.g. invalid_grant: the refresh token was revoked or expired; a new one must be issued.
            throw new HttpRequestException($"Gmail erişim anahtarı alınamadı ({(int)response.StatusCode}){ErrorText(json)}");
        }

        var node = JsonNode.Parse(json);
        var token = node?["access_token"]?.GetValue<string>() ?? throw new HttpRequestException("Gmail erişim anahtarı yanıtı okunamadı.");
        var lifetime = node?["expires_in"]?.GetValue<int>() ?? 3600;
        cache.Set(TokenCacheKey, token, TimeSpan.FromSeconds(Math.Max(60, lifetime - 120)));
        return token;
    }

    /// <summary>RFC 5322 plain-text message; Turkish names and subject as RFC 2047 encoded words, body base64.</summary>
    internal static string BuildMessage(string fromName, string fromEmail, string to, string subject, string body) =>
        string.Join("\r\n",
            $"From: {EncodedWord(fromName)} <{fromEmail}>",
            $"To: <{to}>",
            $"Subject: {EncodedWord(subject)}",
            "MIME-Version: 1.0",
            "Content-Type: text/plain; charset=UTF-8",
            "Content-Transfer-Encoding: base64",
            "",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(body.Replace("\r\n", "\n").Replace("\n", "\r\n")), Base64FormattingOptions.InsertLineBreaks));

    private static string EncodedWord(string text) => $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}?=";

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The provider's error text (never the token or the message body).</summary>
    private static string ErrorText(string raw)
    {
        try
        {
            // Gmail API: {"error":{"message":...}}; OAuth token endpoint: {"error":"invalid_grant","error_description":...}.
            var node = JsonNode.Parse(raw);
            var error = node?["error"];
            var text = (error as JsonObject)?["message"]?.GetValue<string>()
                ?? node?["error_description"]?.GetValue<string>()
                ?? (error is JsonValue v ? v.GetValue<string>() : null);
            return string.IsNullOrWhiteSpace(text) ? string.Empty : ": " + text[..Math.Min(200, text.Length)];
        }
        catch (System.Text.Json.JsonException)
        {
            return string.Empty;
        }
    }
}
