using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>The scraper reads its site address from System Admin settings, so a new address needs no code change.</summary>
public class BolognaSourceSettingsTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") });
        }
    }

    [Fact]
    public async Task Client_uses_the_stored_address_and_follows_changes_after_invalidate()
    {
        var db = TestDb.Create();
        var scopes = new ServiceCollection().AddSingleton(db).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var source = new BolognaSourceSettings(scopes);
        var handler = new CapturingHandler();
        var client = new BolognaClient(new HttpClient(handler), source);

        await client.GetCourseListHtmlAsync("teknoloji_fakultesi-bilgisayar_muhendisligi", default);
        Assert.Equal("https://bolognayeni.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler", handler.Requests[^1].ToString());

        db.SystemSettings.Add(new SystemSetting { Key = BolognaSourceSettings.BaseUrlSetting, Value = "https://bologna2.selcuk.edu.tr" });
        await db.SaveChangesAsync();
        source.Invalidate();

        await client.GetCourseListHtmlAsync("teknoloji_fakultesi-bilgisayar_muhendisligi", default);
        await client.GetCourseDetailHtmlAsync("teknoloji_fakultesi-bilgisayar_muhendisligi", new string('a', 64), default);
        Assert.Equal("https://bologna2.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler", handler.Requests[^2].ToString());
        Assert.StartsWith("https://bologna2.selcuk.edu.tr/ajax/ajax_course_details.php?hash=", handler.Requests[^1].ToString());
    }

    [Fact]
    public async Task Invalid_stored_value_falls_back_to_the_built_in_default()
    {
        var db = TestDb.Create();
        db.SystemSettings.Add(new SystemSetting { Key = BolognaSourceSettings.BaseUrlSetting, Value = "http://127.0.0.1" });
        await db.SaveChangesAsync();
        var scopes = new ServiceCollection().AddSingleton(db).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var source = new BolognaSourceSettings(scopes);
        Assert.Equal(BolognaSourceSettings.DefaultBaseUrl, source.BaseUrl);
        Assert.False(source.IsCustom);
    }
}
