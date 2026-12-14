using System.Diagnostics;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Ai;

/// <summary>What is logged about a call: short, de-identified descriptions only (no raw prompt, no personal data).</summary>
public sealed record AiCallInfo(string Feature, int? ExamId, string PromptSummary, string InputSummary);

public interface IAiGateway
{
    /// <summary>Calls the model and writes an <see cref="AiInvocation"/> row (success or failure) in its own SaveChanges.</summary>
    Task<GeminiResponse> GenerateAsync(AiCallInfo info, GeminiRequest request, CancellationToken ct);
}

public sealed class AiGateway(IGeminiClient client, AppDbContext db, ICurrentUser currentUser) : IAiGateway
{
    public async Task<GeminiResponse> GenerateAsync(AiCallInfo info, GeminiRequest request, CancellationToken ct)
    {
        if (!client.IsConfigured)
        {
            // Nothing was sent anywhere; no invocation to record.
            throw new AiNotConfiguredException();
        }

        var watch = Stopwatch.StartNew();
        var log = new AiInvocation
        {
            OccurredAt = DateTime.UtcNow,
            UserId = currentUser.UserId,
            ExamId = info.ExamId,
            Feature = info.Feature,
            Model = client.Model,
            PromptSummary = Truncate(info.PromptSummary, 500),
            InputSummary = Truncate(info.InputSummary, 1000)
        };

        try
        {
            var response = await client.GenerateJsonAsync(request, ct);
            log.Succeeded = true;
            log.Model = response.Model; // the fallback model when the configured one was busy
            log.ModelVersion = response.ModelVersion;
            return response;
        }
        catch (Exception ex) when (ex is AiUpstreamException or AiNotConfiguredException)
        {
            log.Succeeded = false;
            log.ErrorMessage = Truncate(ex.Message, 1000);
            throw;
        }
        catch (OperationCanceledException)
        {
            log.Succeeded = false;
            log.ErrorMessage = "İstek iptal edildi.";
            throw;
        }
        finally
        {
            log.DurationMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds);
            db.AiInvocations.Add(log);
            // Not tied to the request token: the log row must be written even when the client aborts.
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
