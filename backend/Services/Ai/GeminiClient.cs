using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Common;

namespace SelcukSDS.Api.Services.Ai;

/// <summary>Configuration section "Gemini". The API key comes from user-secrets or the Gemini__ApiKey env var only.</summary>
public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";
    public const string DefaultModel = "gemini-3.8-flash";

    public string? ApiKey { get; set; }
    public string Model { get; set; } = DefaultModel;
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/";

    /// <summary>"low" keeps latency well under the timeout. Leave empty for models without thinking levels.</summary>
    public string? ThinkingLevel { get; set; } = "low";

    public int TimeoutSeconds { get; set; } = 170;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>One generateContent request: a text prompt, an optional inline file and a JSON response schema.</summary>
public sealed record GeminiRequest(string Prompt, JsonObject ResponseSchema, byte[]? InlineData = null, string? InlineMimeType = null);

public sealed record GeminiResponse(string Json, string Model, string? ModelVersion);

/// <summary>Thrown when Gemini:ApiKey is missing; mapped to 503 AI_NOT_CONFIGURED.</summary>
public sealed class AiNotConfiguredException() : Exception("Yapay zekâ servisi yapılandırılmamış (Gemini:ApiKey).");

/// <summary>Thrown when the provider fails, times out or returns an unusable answer; mapped to 502.</summary>
public sealed class AiUpstreamException(string message, Exception? inner = null, string code = ErrorCodes.AiUpstreamFailed)
    : Exception(message, inner)
{
    public string Code { get; } = code;
}

public interface IGeminiClient
{
    bool IsConfigured { get; }
    string Model { get; }
    Task<GeminiResponse> GenerateJsonAsync(GeminiRequest request, CancellationToken ct);
}

/// <summary>
/// Plain REST client for models/{model}:generateContent with structured JSON output.
/// The key travels in the x-goog-api-key header (never in the URL, so it never reaches request logs).
/// </summary>
public sealed class GeminiClient(
    HttpClient http, IOptions<GeminiOptions> options, ILogger<GeminiClient> logger,
    SelcukSDS.Api.Services.SystemAdmin.AiRuntimeSettings? runtime = null) : IGeminiClient
{
    // Turkish text and markup stay readable in the request (prompt traceability); content is still valid JSON.
    private static readonly JsonSerializerOptions RequestJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly GeminiOptions _options = options.Value;

    private string? ApiKey => runtime is null ? _options.ApiKey : runtime.ApiKey;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
    public string Model => runtime?.Model
        ?? (string.IsNullOrWhiteSpace(_options.Model) ? GeminiOptions.DefaultModel : _options.Model.Trim());

    public async Task<GeminiResponse> GenerateJsonAsync(GeminiRequest request, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            throw new AiNotConfiguredException();
        }

        var parts = new JsonArray();
        if (request.InlineData is { Length: > 0 })
        {
            parts.Add(new JsonObject
            {
                ["inline_data"] = new JsonObject
                {
                    ["mime_type"] = request.InlineMimeType ?? "application/pdf",
                    ["data"] = Convert.ToBase64String(request.InlineData)
                }
            });
        }
        parts.Add(new JsonObject { ["text"] = request.Prompt });

        var generationConfig = new JsonObject
        {
            ["responseMimeType"] = "application/json",
            ["responseSchema"] = request.ResponseSchema.DeepClone()
        };
        if (!string.IsNullOrWhiteSpace(_options.ThinkingLevel))
        {
            generationConfig["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = _options.ThinkingLevel.Trim() };
        }

        var body = new JsonObject
        {
            ["contents"] = new JsonArray { new JsonObject { ["role"] = "user", ["parts"] = parts } },
            ["generationConfig"] = generationConfig
        };

        var baseUrl = _options.BaseUrl.EndsWith('/') ? _options.BaseUrl : _options.BaseUrl + "/";
        var url = $"{baseUrl}models/{Uri.EscapeDataString(Model)}:generateContent";
        var payload = body.ToJsonString(RequestJson);

        // One overall deadline covers every attempt, so a retry never extends the caller's wait.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds)));

        var watch = Stopwatch.StartNew();
        for (var attempt = 1; ; attempt++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            message.Headers.Add("x-goog-api-key", ApiKey);

            string raw;
            HttpStatusCode status;
            try
            {
                using var response = await http.SendAsync(message, timeout.Token);
                status = response.StatusCode;
                raw = await response.Content.ReadAsStringAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new AiUpstreamException($"Yapay zekâ servisi {_options.TimeoutSeconds} saniye içinde yanıt vermedi.");
            }
            catch (HttpRequestException ex)
            {
                throw new AiUpstreamException("Yapay zekâ servisine ulaşılamadı.", ex);
            }

            if ((int)status is >= 200 and < 300)
            {
                logger.LogInformation("Gemini call succeeded in {Elapsed} ms (attempt {Attempt}).", watch.ElapsedMilliseconds, attempt);
                return ParseResponse(raw, Model);
            }

            // Log only the status and the provider's error message; the request body is never logged.
            var providerMessage = TryReadErrorMessage(raw);
            logger.LogWarning("Gemini call failed: {Status} {Message} (attempt {Attempt})", (int)status, providerMessage, attempt);

            if (attempt < MaxAttempts && IsTransient(status))
            {
                try
                {
                    await Task.Delay(RetryDelay(attempt), timeout.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new AiUpstreamException($"Yapay zekâ servisi {_options.TimeoutSeconds} saniye içinde yanıt vermedi.");
                }
                continue;
            }

            throw new AiUpstreamException(status == HttpStatusCode.ServiceUnavailable
                ? "Yapay zekâ servisi şu an yoğun (503); birkaç dakika sonra tekrar deneyin."
                : $"Yapay zekâ servisi hata döndü ({(int)status}).");
        }
    }

    /// <summary>Attempts per call; overload answers (429/500/503) are retried with a short backoff.</summary>
    internal const int MaxAttempts = 3;

    internal static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError
            or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    internal static TimeSpan RetryDelay(int attempt) => TimeSpan.FromSeconds(attempt * 3);

    internal static GeminiResponse ParseResponse(string raw, string model)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(raw);
        }
        catch (JsonException ex)
        {
            throw new AiUpstreamException("Yapay zekâ yanıtı okunamadı.", ex);
        }

        var blockReason = root?["promptFeedback"]?["blockReason"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(blockReason))
        {
            throw new AiUpstreamException($"Yapay zekâ isteği engelledi ({blockReason}).");
        }

        var candidate = root?["candidates"]?.AsArray().FirstOrDefault();
        if (candidate is null)
        {
            throw new AiUpstreamException("Yapay zekâ boş yanıt döndü.");
        }

        var finishReason = candidate["finishReason"]?.GetValue<string>();
        if (finishReason is not null && finishReason != "STOP")
        {
            throw new AiUpstreamException($"Yapay zekâ yanıtı tamamlanamadı ({finishReason}).");
        }

        var text = new StringBuilder();
        foreach (var part in candidate["content"]?["parts"]?.AsArray() ?? [])
        {
            if (part?["thought"]?.GetValue<bool>() == true) continue;
            var t = part?["text"]?.GetValue<string>();
            if (t is not null) text.Append(t);
        }

        var json = StripCodeFences(text.ToString());
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new AiUpstreamException("Yapay zekâ boş yanıt döndü.");
        }

        var version = root?["modelVersion"]?.GetValue<string>();
        return new GeminiResponse(json, model, string.IsNullOrWhiteSpace(version) ? null : version);
    }

    internal static string StripCodeFences(string text)
    {
        var t = text.Trim();
        if (!t.StartsWith("```", StringComparison.Ordinal)) return t;
        var firstNewLine = t.IndexOf('\n');
        if (firstNewLine < 0) return string.Empty;
        t = t[(firstNewLine + 1)..];
        var end = t.LastIndexOf("```", StringComparison.Ordinal);
        return (end >= 0 ? t[..end] : t).Trim();
    }

    private static string TryReadErrorMessage(string raw)
    {
        try
        {
            var message = JsonNode.Parse(raw)?["error"]?["message"]?.GetValue<string>();
            return message is null ? string.Empty : message[..Math.Min(300, message.Length)];
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
