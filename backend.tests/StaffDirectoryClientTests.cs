using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class StaffDirectoryClientTests
{
    /// <summary>Answers by path; any other path fails like an unreachable page.</summary>
    private sealed class PathHandler(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (Requested) Requested.Add(path);
            return pages.TryGetValue(path, out var html)
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html) })
                : throw new HttpRequestException("timeout");
        }
    }

    private static string Card(string name, string email, string role) => $"""
        <li class="phone-dir-card"><div class="phone-dir-card__main">
          <h2><a href="/icerik/personelbilgi/{email.Split('@')[0]}" class="phone-dir-card__name-link">
            <span class="phone-dir-card__inline-unvan">Prof. Dr.</span> {name}</a></h2>
          <a href="mailto:{email}" class="phone-dir-card__email">{email}</a>
          <div class="phone-dir-card__dept">Bilgisayar Mühendisliği</div>
          <div class="phone-dir-card__role">({role})</div>
          <div class="phone-dir-card__location">Teknoloji Fakültesi</div>
        </div></li>
        """;

    private static StaffDirectoryClient Client(PathHandler handler) =>
        new(new HttpClient(handler), new MemoryCache(new MemoryCacheOptions()), NullLogger<StaffDirectoryClient>.Instance);

    [Fact]
    public async Task Reads_the_technology_department_units_directly_when_the_index_does_not_load()
    {
        var handler = new PathHandler(new Dictionary<string, string>
        {
            ["/icerik/telefon-rehberi/birim/6465"] = "<ul>" + Card("DENİZ DEKAN", "ddekan@selcuk.edu.tr", "Dekan - Bilgisayar Bilimleri A.B.D. Başkanı") + "</ul>"
        });

        var entries = (await Client(handler).LoadAsync(default)).Values.ToList();

        var dean = Assert.Single(entries);
        Assert.True(StaffDirectoryParser.IsTechnologyDean(dean));
        Assert.Contains("/icerik/telefon-rehberi", handler.Requested);
        Assert.All(StaffDirectoryClient.FallbackUnitIds, id => Assert.Contains($"/icerik/telefon-rehberi/birim/{id}", handler.Requested));
    }

    [Fact]
    public async Task Reports_the_directory_as_unavailable_when_no_page_loads()
    {
        await Assert.ThrowsAsync<BolognaUnavailableException>(() => Client(new PathHandler([])).LoadAsync(default));
    }
}
