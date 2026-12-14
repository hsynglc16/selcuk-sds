using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Services.Email;

namespace SelcukSDS.Tests;

public class GmailApiEmailSenderTests
{
    private sealed class GoogleHandler(HttpStatusCode tokenStatus = HttpStatusCode.OK, string? tokenBody = null) : HttpMessageHandler
    {
        public List<(string Url, string? Auth, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            var json = request.RequestUri!.Host == "oauth2.googleapis.com"
                ? tokenBody ?? """{"access_token":"ya29.test","expires_in":3599,"token_type":"Bearer"}"""
                : """{"id":"m1","threadId":"t1"}""";
            var status = request.RequestUri.Host == "oauth2.googleapis.com" ? tokenStatus : HttpStatusCode.OK;
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static GmailApiEmailSender Sender(HttpMessageHandler handler, GmailApiOptions? gmail = null) => new(
        new HttpClient(handler),
        Options.Create(gmail ?? new GmailApiOptions { ClientId = "cid", ClientSecret = "secret", RefreshToken = "1//refresh" }),
        Options.Create(new SmtpOptions { From = "sdsselcuk72@gmail.com", FromName = "Selçuk SDS", LoginUrl = "https://sds.test/login" }),
        new MemoryCache(new MemoryCacheOptions()));

    private static string FromBase64Url(string s) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + (4 - s.Length % 4) % 4, '=')));

    [Fact]
    public async Task Sends_utf8_plain_text_with_a_token_from_the_refresh_token_and_reuses_the_token()
    {
        var handler = new GoogleHandler();
        var sender = Sender(handler);

        await sender.SendAsync("hoca@selcuk.edu.tr", "Sınav Değerlendirme Sistemi – Giriş Bilgileriniz", "Sayın Ayşe Çelik,\nŞifre: X");
        await sender.SendAsync("baska@selcuk.edu.tr", "Konu", "Gövde");

        Assert.Equal(3, handler.Calls.Count); // one token request, two sends
        var token = handler.Calls[0];
        Assert.Equal("https://oauth2.googleapis.com/token", token.Url);
        Assert.Contains("grant_type=refresh_token", token.Body);
        Assert.Contains("refresh_token=1%2F%2Frefresh", token.Body);

        var send = handler.Calls[1];
        Assert.Equal("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", send.Url);
        Assert.Equal("Bearer ya29.test", send.Auth);
        var mime = FromBase64Url(JsonNode.Parse(send.Body)!["raw"]!.GetValue<string>());
        Assert.Contains("To: <hoca@selcuk.edu.tr>", mime);
        Assert.Contains($"From: =?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes("Selçuk SDS"))}?= <sdsselcuk72@gmail.com>", mime);
        Assert.Contains($"Subject: =?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes("Sınav Değerlendirme Sistemi – Giriş Bilgileriniz"))}?=", mime);
        var bodyPart = mime[(mime.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
        Assert.Equal("Sayın Ayşe Çelik,\r\nŞifre: X", Encoding.UTF8.GetString(Convert.FromBase64String(bodyPart)));
        Assert.Equal((true, "https://sds.test/login", GmailApiEmailSender.StatusHost), (sender.IsConfigured, sender.LoginUrl, sender.Status.Host));
    }

    [Fact]
    public async Task Revoked_refresh_token_throws_so_the_caller_falls_back_to_the_list()
    {
        var handler = new GoogleHandler(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Token has been expired or revoked."}""");

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Sender(handler).SendAsync("x@y.com", "s", "b"));

        Assert.Contains("Token has been expired or revoked", ex.Message);
        Assert.Single(handler.Calls); // nothing was sent
    }

    [Fact]
    public async Task Is_not_configured_without_the_refresh_token()
    {
        var sender = Sender(new GoogleHandler(), new GmailApiOptions { ClientId = "cid", ClientSecret = "secret" });

        Assert.False(sender.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync("x@y.com", "s", "b"));
    }
}
