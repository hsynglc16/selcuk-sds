using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Services.Ai;

namespace SelcukSDS.Tests;

public class GeminiClientRetryTests
{
    private const string OkBody =
        """{"candidates":[{"content":{"parts":[{"text":"{\"ok\":true}"}]},"finishReason":"STOP"}],"modelVersion":"m1"}""";

    private sealed class SequenceHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var status = statuses[Math.Min(Calls, statuses.Length - 1)];
            Calls++;
            Paths.Add(request.RequestUri!.AbsolutePath);
            var body = status == HttpStatusCode.OK ? OkBody : """{"error":{"message":"busy"}}""";
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static GeminiClient Client(HttpMessageHandler handler, string? fallback = null, int primarySeconds = 60) => new(
        new HttpClient(handler),
        Options.Create(new GeminiOptions
        {
            ApiKey = "test-key", BaseUrl = "https://gemini.test/", TimeoutSeconds = 60, Model = "main-model",
            FallbackModel = fallback, PrimaryAttemptSeconds = primarySeconds
        }),
        NullLogger<GeminiClient>.Instance);

    /// <summary>The main model never answers; the fallback model answers at once.</summary>
    private sealed class SlowMainHandler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            if (request.RequestUri.AbsolutePath.Contains("main-model")) await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(OkBody, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Busy_main_model_moves_to_the_fallback_model_at_once()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var response = await Client(handler, fallback: "backup-model").GenerateJsonAsync(Request(), CancellationToken.None);

        Assert.Equal("backup-model", response.Model);
        Assert.Equal(["/models/main-model:generateContent", "/models/backup-model:generateContent"], handler.Paths);
    }

    [Fact]
    public async Task Slow_main_model_moves_to_the_fallback_model_within_the_deadline()
    {
        var handler = new SlowMainHandler();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var response = await Client(handler, fallback: "backup-model", primarySeconds: 1).GenerateJsonAsync(Request(), CancellationToken.None);

        Assert.Equal("backup-model", response.Model);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0.5, 30);
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task Without_a_fallback_the_main_model_is_retried()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var response = await Client(handler).GenerateJsonAsync(Request(), CancellationToken.None);

        Assert.Equal("main-model", response.Model);
        Assert.All(handler.Paths, p => Assert.Contains("main-model", p));
    }

    private static GeminiRequest Request() => new("prompt", new JsonObject { ["type"] = "OBJECT" });

    [Fact]
    public async Task Retries_overload_answer_and_returns_the_next_success()
    {
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var response = await Client(handler).GenerateJsonAsync(Request(), CancellationToken.None);

        Assert.Equal("{\"ok\":true}", response.Json);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task Does_not_retry_a_client_error()
    {
        var handler = new SequenceHandler(HttpStatusCode.BadRequest, HttpStatusCode.OK);

        var ex = await Assert.ThrowsAsync<AiUpstreamException>(
            () => Client(handler).GenerateJsonAsync(Request(), CancellationToken.None));

        Assert.Equal(1, handler.Calls);
        Assert.Contains("400", ex.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    public void Only_overload_statuses_are_transient(HttpStatusCode status, bool expected) =>
        Assert.Equal(expected, GeminiClient.IsTransient(status));
}
