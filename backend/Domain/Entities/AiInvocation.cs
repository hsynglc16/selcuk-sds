namespace SelcukSDS.Api.Domain.Entities;

/// <summary>
/// One row per call to the external AI provider (yönerge §4: the model and its version are recorded).
/// Append-only. Never stores raw prompts or personal data: only short, de-identified summaries.
/// </summary>
public class AiInvocation
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public int? UserId { get; set; }
    public int? ExamId { get; set; }

    /// <summary>See <see cref="AiFeatures"/>.</summary>
    public string Feature { get; set; } = string.Empty;

    /// <summary>Configured model name, e.g. "gemini-3.8-flash".</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>Model version reported by the provider (response "modelVersion"), when available.</summary>
    public string? ModelVersion { get; set; }

    public string PromptSummary { get; set; } = string.Empty;
    public string InputSummary { get; set; } = string.Empty;
    public bool Succeeded { get; set; }
    public string? ErrorMessage { get; set; }
    public int DurationMs { get; set; }
}

public static class AiFeatures
{
    public const string AnswerKeyParsing = "AnswerKeyParsing";
    public const string OutcomeMapping = "OutcomeMapping";
    public const string ImprovementSuggestions = "ImprovementSuggestions";
    public const string GeneralEvaluation = "GeneralEvaluation";
}
