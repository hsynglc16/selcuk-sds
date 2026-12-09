using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Services.Ai;

namespace SelcukSDS.Tests.TestSupport;

/// <summary>Fake Gemini endpoint: records each request and answers with a canned generateContent response.</summary>
internal sealed class FakeGeminiHandler : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];
    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => Ok("{}");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Calls.Add((request, body));
        return Responder(request);
    }

    public string LastBody => Calls[^1].Body;

    /// <summary>A successful response whose single text part is <paramref name="json"/>.</summary>
    public static HttpResponseMessage Ok(string json, string modelVersion = "gemini-3.8-flash-001", string finishReason = "STOP")
    {
        var payload = new JsonObject
        {
            ["candidates"] = new JsonArray
            {
                new JsonObject
                {
                    ["content"] = new JsonObject
                    {
                        ["role"] = "model",
                        ["parts"] = new JsonArray { new JsonObject { ["text"] = json } }
                    },
                    ["finishReason"] = finishReason
                }
            },
            ["modelVersion"] = modelVersion
        };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
    }

    public static GeminiClient Client(FakeGeminiHandler handler, string? apiKey = "test-key") =>
        new(new HttpClient(handler), Options.Create(new GeminiOptions { ApiKey = apiKey }), NullLogger<GeminiClient>.Instance);
}

/// <summary>
/// Creates an implementation of any interface where only the given methods are implemented
/// (others throw), so tests do not break when the interface grows.
/// </summary>
public class PartialFake<T> : DispatchProxy where T : class
{
    private Dictionary<string, Func<object?[]?, object?>> _handlers = [];

    public static T Create(Dictionary<string, Func<object?[]?, object?>> handlers)
    {
        var proxy = DispatchProxy.Create<T, PartialFake<T>>();
        ((PartialFake<T>)(object)proxy)._handlers = handlers;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        _handlers.TryGetValue(targetMethod!.Name, out var handler)
            ? handler(args)
            : throw new NotImplementedException(targetMethod.Name);
}
