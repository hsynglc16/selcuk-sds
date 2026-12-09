using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Ai;

public interface IAiOutcomeMappingService
{
    /// <summary>Suggests question → outcome links (primary/secondary, share, rationale). Nothing is saved.</summary>
    Task<ServiceResult<SuggestOutcomeMappingResponse>> SuggestAsync(
        int examId, SuggestOutcomeMappingRequest request, CancellationToken ct);
}

public sealed class AiOutcomeMappingService(AppDbContext db, IAiExamDataSource data, IAiGateway gateway) : IAiOutcomeMappingService
{
    private const int MaxQuestionTextChars = 1500;

    public async Task<ServiceResult<SuggestOutcomeMappingResponse>> SuggestAsync(
        int examId, SuggestOutcomeMappingRequest request, CancellationToken ct)
    {
        var questionCount = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => (int?)e.QuestionCount).FirstOrDefaultAsync(ct);
        if (questionCount is null)
        {
            return Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var outcomesResult = await data.GetOutcomesAsync(examId, ct);
        if (!outcomesResult.IsSuccess)
        {
            return Fail(outcomesResult.ErrorType!.Value, outcomesResult.Error!);
        }

        var outcomes = outcomesResult.Value!;
        if (outcomes.Count == 0)
        {
            return Fail(ServiceErrorType.Validation, "Bu ders açılışına bağlı öğrenme çıktısı yok; önce Bologna çıktılarını içe aktarın.");
        }

        var questions = (request.Questions ?? [])
            .Where(q => q.Number >= 1 && q.Number <= questionCount)
            .GroupBy(q => q.Number).Select(g => g.First())
            .OrderBy(q => q.Number)
            .Select(q => (q.Number, Text: Truncate(q.Text?.Trim() ?? string.Empty, MaxQuestionTextChars)))
            .ToList();

        if (questions.Count == 0 || questions.All(q => q.Text.Length == 0))
        {
            return Fail(ServiceErrorType.Validation,
                "Soru metni yok. Önce soru dosyasını yapay zekâ ile ayrıştırın veya soru metinlerini girin.");
        }

        var response = await gateway.GenerateAsync(
            new AiCallInfo(AiFeatures.OutcomeMapping, examId,
                "Soru–öğrenme çıktısı eşleştirme önerisi (birincil/ikincil, puan payı, gerekçe).",
                $"{questions.Count} soru metni ve {outcomes.Count} ders öğrenme çıktısı; öğrenci verisi içermez."),
            new GeminiRequest(BuildPrompt(questions, outcomes), Schema), ct);

        var output = AiJson.Deserialize<ModelOutput>(response.Json);
        var (suggestions, warnings) = Normalize(output, outcomes, questions.Select(q => q.Number).ToHashSet());

        return ServiceResult<SuggestOutcomeMappingResponse>.Ok(new SuggestOutcomeMappingResponse(
            examId, response.Model, response.ModelVersion, suggestions, warnings));
    }

    /// <summary>
    /// Keeps only known questions/outcome codes, guarantees exactly one Primary per question and integer shares
    /// that sum to 100 (so the outcome success computation never double-counts a question's points).
    /// </summary>
    internal static (List<OutcomeMappingSuggestionDto>, List<string>) Normalize(
        ModelOutput output, IReadOnlyList<AiOutcome> outcomes, IReadOnlySet<int> requestedQuestions)
    {
        var byCode = outcomes.ToDictionary(o => o.Code.Trim(), o => o, StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var result = new List<OutcomeMappingSuggestionDto>();
        var seenQuestions = new HashSet<int>();

        foreach (var s in output.Suggestions ?? [])
        {
            if (!requestedQuestions.Contains(s.QuestionNumber) || !seenQuestions.Add(s.QuestionNumber))
            {
                warnings.Add($"Soru {s.QuestionNumber} için gelen öneri geçersiz veya tekrar; elendi.");
                continue;
            }

            var links = new List<(AiOutcome Outcome, bool Primary, decimal Share, string Rationale)>();
            foreach (var link in s.Outcomes ?? [])
            {
                if (string.IsNullOrWhiteSpace(link.Code) || !byCode.TryGetValue(link.Code.Trim(), out var outcome))
                {
                    warnings.Add($"Soru {s.QuestionNumber}: bilinmeyen çıktı kodu \"{link.Code}\" elendi.");
                    continue;
                }

                if (links.Any(l => l.Outcome.Id == outcome.Id)) continue;
                links.Add((outcome,
                    string.Equals(link.Relation, nameof(OutcomeRelation.Primary), StringComparison.OrdinalIgnoreCase),
                    Math.Max(0m, link.Share ?? 0m),
                    (link.Rationale ?? string.Empty).Trim()));
            }

            if (links.Count == 0)
            {
                warnings.Add($"Soru {s.QuestionNumber} için geçerli çıktı önerisi yok.");
                continue;
            }

            // Exactly one primary: the one the model marked with the largest share, else the largest share overall.
            var primary = links.Where(l => l.Primary).OrderByDescending(l => l.Share).Select(l => l.Outcome.Id).FirstOrDefault();
            if (primary == 0) primary = links.OrderByDescending(l => l.Share).First().Outcome.Id;

            var ordered = links.OrderByDescending(l => l.Outcome.Id == primary).ThenByDescending(l => l.Share).ToList();
            var shares = DistributeShares(ordered.Select(l => l.Share).ToList());

            result.Add(new OutcomeMappingSuggestionDto(s.QuestionNumber, ordered.Select((l, i) => new SuggestedOutcomeLinkDto(
                l.Outcome.Id,
                l.Outcome.Code,
                l.Outcome.Id == primary ? OutcomeRelation.Primary : OutcomeRelation.Secondary,
                shares[i],
                l.Rationale)).ToList()));
        }

        var missing = requestedQuestions.Except(seenQuestions).OrderBy(n => n).ToList();
        if (missing.Count > 0)
        {
            warnings.Add($"Öneri gelmeyen sorular: {string.Join(", ", missing.Select(n => $"S{n}"))}.");
        }

        result.Sort((a, b) => a.QuestionNumber.CompareTo(b.QuestionNumber));
        return (result, warnings);
    }

    /// <summary>Scales shares to integers summing to 100; the rounding remainder goes to the first (primary) entry.</summary>
    internal static List<decimal> DistributeShares(IReadOnlyList<decimal> raw)
    {
        var total = raw.Sum();
        var scaled = total <= 0
            ? raw.Select(_ => Math.Floor(100m / raw.Count)).ToList()
            : raw.Select(s => Math.Floor(s * 100m / total)).ToList();
        scaled[0] += 100m - scaled.Sum();
        return scaled;
    }

    private static string BuildPrompt(IReadOnlyList<(int Number, string Text)> questions, IReadOnlyList<AiOutcome> outcomes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Bir üniversite dersinin sınav sorularını, dersin Bologna öğrenme çıktılarıyla eşleştir.");
        sb.AppendLine("Kurallar:");
        sb.AppendLine("- Her soru için ölçtüğü çıktıları seç: tam olarak bir tane Primary (birincil), gerekiyorsa Secondary (ikincil).");
        sb.AppendLine("- share: sorunun puanının o çıktıya düşen yüzdesi (0–100); bir sorunun payları toplamı 100 olmalı.");
        sb.AppendLine("- rationale: Türkçe, en fazla bir cümlelik kısa gerekçe.");
        sb.AppendLine("- Yalnızca aşağıdaki çıktı kodlarını kullan; emin değilsen yalnızca birincil çıktıyı ver.");
        sb.AppendLine("- Metni boş sorular için de en olası çıktıyı öner ve gerekçede metin olmadığını belirt.");
        sb.AppendLine();
        sb.AppendLine("Öğrenme çıktıları:");
        foreach (var o in outcomes) sb.AppendLine($"{o.Code}: {o.Description}");
        sb.AppendLine();
        sb.AppendLine("Sorular:");
        foreach (var q in questions) sb.AppendLine($"S{q.Number}: {(q.Text.Length == 0 ? "(metin yok)" : q.Text)}");
        return sb.ToString();
    }

    private static readonly JsonObject Schema = AiJson.Obj(new JsonObject
    {
        ["suggestions"] = AiJson.Arr(AiJson.Obj(new JsonObject
        {
            ["questionNumber"] = AiJson.Int(),
            ["outcomes"] = AiJson.Arr(AiJson.Obj(new JsonObject
            {
                ["code"] = AiJson.Str(),
                ["relation"] = AiJson.Str(false, nameof(OutcomeRelation.Primary), nameof(OutcomeRelation.Secondary)),
                ["share"] = AiJson.Num(),
                ["rationale"] = AiJson.Str()
            }, "code", "relation", "share", "rationale"))
        }, "questionNumber", "outcomes"))
    }, "suggestions");

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static ServiceResult<SuggestOutcomeMappingResponse> Fail(ServiceErrorType type, string message) =>
        ServiceResult<SuggestOutcomeMappingResponse>.Fail(type, message);

    internal sealed class ModelOutput
    {
        public List<ModelSuggestion>? Suggestions { get; set; }
    }

    internal sealed class ModelSuggestion
    {
        public int QuestionNumber { get; set; }
        public List<ModelLink>? Outcomes { get; set; }
    }

    internal sealed class ModelLink
    {
        public string? Code { get; set; }
        public string? Relation { get; set; }
        public decimal? Share { get; set; }
        public string? Rationale { get; set; }
    }
}
