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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var status = statuses[Math.Min(Calls, statuses.Length - 1)];
            Calls++;
            var body = status == HttpStatusCode.OK ? OkBody : """{"error":{"message":"busy"}}""";
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static GeminiClient Client(HttpMessageHandler handler) => new(
        new HttpClient(handler),
        Options.Create(new GeminiOptions { ApiKey = "test-key", BaseUrl = "https://gemini.test/", TimeoutSeconds = 60 }),
        NullLogger<GeminiClient>.Instance);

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
