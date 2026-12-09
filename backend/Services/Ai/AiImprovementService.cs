using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Ai;

public interface IAiImprovementService
{
    Task<ServiceResult<GenerateImprovementSuggestionsResponse>> GenerateAsync(int examId, CancellationToken ct);
    Task<ServiceResult<IReadOnlyList<ImprovementSuggestionDto>>> ListAsync(int examId, CancellationToken ct);
    Task<ServiceResult<ImprovementSuggestionDto>> AcceptAsync(int examId, int suggestionId, string? note, CancellationToken ct);
    Task<ServiceResult<ImprovementSuggestionDto>> EditAsync(int examId, int suggestionId, EditImprovementSuggestionRequest request, CancellationToken ct);
    Task<ServiceResult<ImprovementSuggestionDto>> RejectAsync(int examId, int suggestionId, string? note, CancellationToken ct);
    Task<ServiceResult<ImprovementSuggestionDto>> AddInstructorEvaluationAsync(int examId, AddInstructorEvaluationRequest request, CancellationToken ct);
}

public static class SuggestionMetrics
{
    public const string QuestionSuccessRate = "QuestionSuccessRate";
    public const string WrongOptionRate = "WrongOptionRate";
    public const string OutcomeSuccessRate = "OutcomeSuccessRate";
}

/// <summary>
/// Improvement suggestions grounded in the computed analysis (yönerge §4, §8.8). The server computes the numbers,
/// sends only de-identified aggregates, and drops any AI suggestion whose reference or cited rate does not match.
/// </summary>
public sealed class AiImprovementService(
    AppDbContext db,
    IAiExamDataSource data,
    IAiGateway gateway,
    ICurrentUser currentUser,
    IAuditLogger audit) : IAiImprovementService
{
    /// <summary>Allowed difference (percentage points) between a cited rate and the computed one.</summary>
    public const decimal RateTolerance = 1m;

    public async Task<ServiceResult<GenerateImprovementSuggestionsResponse>> GenerateAsync(int examId, CancellationToken ct)
    {
        var aggregatesResult = await data.GetAggregatesAsync(examId, ct);
        if (!aggregatesResult.IsSuccess)
        {
            return ServiceResult<GenerateImprovementSuggestionsResponse>.Fail(
                aggregatesResult.ErrorType!.Value, aggregatesResult.Error!, aggregatesResult.Code);
        }

        var aggregates = aggregatesResult.Value!;
        var response = await gateway.GenerateAsync(
            new AiCallInfo(AiFeatures.ImprovementSuggestions, examId,
                "Sınav başarı verilerine dayalı iyileştirme önerileri (her öneri bir soru/çıktı ve oranla gerekçelendirilir).",
                $"Kimliksizleştirilmiş toplu veriler: {aggregates.Participants} katılımcı, {aggregates.Questions.Count} soru oranı, " +
                $"{aggregates.Outcomes.Count} çıktı oranı; ad/numara gönderilmez."),
            new GeminiRequest(BuildPrompt(aggregates), Schema), ct);

        var output = AiJson.Deserialize<ModelOutput>(response.Json);
        var (accepted, rejectedReasons) = Validate(output, aggregates);
        var modelLabel = response.ModelVersion is null || response.ModelVersion == response.Model
            ? response.Model
            : $"{response.Model} ({response.ModelVersion})";

        // A new run replaces the previous run's unreviewed drafts; reviewed suggestions are kept.
        var oldDrafts = await db.ImprovementSuggestions
            .Where(s => s.ExamId == examId && s.Source == SuggestionSource.Ai && s.Status == SuggestionStatus.Draft)
            .ToListAsync(ct);
        db.ImprovementSuggestions.RemoveRange(oldDrafts);

        var now = DateTime.UtcNow;
        foreach (var s in accepted)
        {
            s.ExamId = examId;
            s.Model = modelLabel;
            s.CreatedAt = now;
            s.CreatedById = currentUser.UserId;
            db.ImprovementSuggestions.Add(s);
        }

        await db.SaveChangesAsync(ct);

        var all = (await ListAsync(examId, ct)).Value!;
        return ServiceResult<GenerateImprovementSuggestionsResponse>.Ok(new GenerateImprovementSuggestionsResponse(
            examId, response.Model, response.ModelVersion, accepted.Count, rejectedReasons.Count, rejectedReasons, all));
    }

    /// <summary>Checks every suggestion against the exact aggregates that were sent to the model.</summary>
    internal static (List<ImprovementSuggestion> Accepted, List<string> RejectedReasons) Validate(
        ModelOutput output, AiExamAggregates aggregates)
    {
        var questions = aggregates.Questions.ToDictionary(q => q.Number);
        var outcomes = aggregates.Outcomes.ToDictionary(o => o.Code.Trim(), StringComparer.OrdinalIgnoreCase);
        var accepted = new List<ImprovementSuggestion>();
        var rejected = new List<string>();

        foreach (var (s, index) in (output.Suggestions ?? []).Select((s, i) => (s, i + 1)))
        {
            var label = $"Öneri {index}";
            if (string.IsNullOrWhiteSpace(s.Text))
            {
                rejected.Add($"{label}: metin boş.");
                continue;
            }

            if (s.CitedRate is null)
            {
                rejected.Add($"{label}: oran belirtilmemiş.");
                continue;
            }

            AiQuestionAggregate? question = null;
            if (s.QuestionNumber is not null && !questions.TryGetValue(s.QuestionNumber.Value, out question))
            {
                rejected.Add($"{label}: S{s.QuestionNumber} sınavda yok.");
                continue;
            }

            AiOutcomeAggregate? outcome = null;
            if (!string.IsNullOrWhiteSpace(s.OutcomeCode) && !outcomes.TryGetValue(s.OutcomeCode.Trim(), out outcome))
            {
                rejected.Add($"{label}: {s.OutcomeCode} çıktısı bu sınavda ölçülmüyor.");
                continue;
            }

            decimal? actual;
            string? option = null;
            switch (s.Metric)
            {
                case SuggestionMetrics.QuestionSuccessRate when question is not null:
                    actual = question.SuccessRate;
                    break;
                case SuggestionMetrics.WrongOptionRate when question is not null:
                    option = string.IsNullOrWhiteSpace(s.Option) ? question.MostChosenWrongOption : s.Option.Trim().ToUpperInvariant();
                    actual = option is not null && question.WrongOptionRates.TryGetValue(option, out var rate) ? rate : null;
                    if (actual is null)
                    {
                        rejected.Add($"{label}: S{question.Number} için \"{s.Option}\" yanlış şık oranı yok.");
                        continue;
                    }
                    break;
                case SuggestionMetrics.OutcomeSuccessRate when outcome is not null:
                    actual = outcome.SuccessRate;
                    break;
                default:
                    rejected.Add($"{label}: ilgili soru/çıktı ile ölçüt ({s.Metric}) uyuşmuyor.");
                    continue;
            }

            if (Math.Abs(s.CitedRate.Value - actual.Value) > RateTolerance)
            {
                rejected.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{label}: belirtilen oran %{s.CitedRate.Value:0.##}, hesaplanan %{actual.Value:0.##} — tutarsız."));
                continue;
            }

            accepted.Add(new ImprovementSuggestion
            {
                Source = SuggestionSource.Ai,
                Text = s.Text.Trim(),
                OriginalText = s.Text.Trim(),
                RelatedQuestionNumber = question?.Number,
                RelatedOutcomeId = outcome?.Id,
                Metric = s.Metric,
                RelatedOption = option,
                // Store the computed value, so the screen shows the same number as the analysis.
                CitedRate = actual.Value,
                Status = SuggestionStatus.Draft
            });
        }

        return (accepted, rejected);
    }

    public async Task<ServiceResult<IReadOnlyList<ImprovementSuggestionDto>>> ListAsync(int examId, CancellationToken ct)
    {
        var items = await db.ImprovementSuggestions.AsNoTracking()
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .ToListAsync(ct);
        var codes = await OutcomeCodesAsync(examId, items.Select(i => i.RelatedOutcomeId), ct);
        return ServiceResult<IReadOnlyList<ImprovementSuggestionDto>>.Ok(items.Select(i => ToDto(i, codes)).ToList());
    }

    public Task<ServiceResult<ImprovementSuggestionDto>> AcceptAsync(int examId, int suggestionId, string? note, CancellationToken ct) =>
        ReviewAsync(examId, suggestionId, s =>
        {
            s.Status = SuggestionStatus.Accepted;
            if (note is not null) s.InstructorNote = Clean(note);
        }, ct);

    public Task<ServiceResult<ImprovementSuggestionDto>> RejectAsync(int examId, int suggestionId, string? note, CancellationToken ct) =>
        ReviewAsync(examId, suggestionId, s =>
        {
            s.Status = SuggestionStatus.Rejected;
            if (note is not null) s.InstructorNote = Clean(note);
        }, ct);

    public Task<ServiceResult<ImprovementSuggestionDto>> EditAsync(
        int examId, int suggestionId, EditImprovementSuggestionRequest request, CancellationToken ct) =>
        ReviewAsync(examId, suggestionId, s =>
        {
            s.OriginalText ??= s.Text;
            s.Text = request.Text.Trim();
            s.InstructorNote = Clean(request.InstructorNote);
            s.Status = s.Source == SuggestionSource.Instructor ? SuggestionStatus.Accepted : SuggestionStatus.Edited;
        }, ct);

    public async Task<ServiceResult<ImprovementSuggestionDto>> AddInstructorEvaluationAsync(
        int examId, AddInstructorEvaluationRequest request, CancellationToken ct)
    {
        var questionCount = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => (int?)e.QuestionCount).FirstOrDefaultAsync(ct);
        if (questionCount is null)
        {
            return ServiceResult<ImprovementSuggestionDto>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        if (request.RelatedQuestionNumber is { } q && (q < 1 || q > questionCount))
        {
            return ServiceResult<ImprovementSuggestionDto>.Fail(ServiceErrorType.Validation, $"S{q} bu sınavda yok.");
        }

        if (request.RelatedOutcomeId is { } outcomeId)
        {
            var outcomes = await data.GetOutcomesAsync(examId, ct);
            if (!outcomes.IsSuccess || outcomes.Value!.All(o => o.Id != outcomeId))
            {
                return ServiceResult<ImprovementSuggestionDto>.Fail(ServiceErrorType.Validation, "Seçilen çıktı bu dersin çıktı kümesinde yok.");
            }
        }

        var entity = new ImprovementSuggestion
        {
            ExamId = examId,
            Source = SuggestionSource.Instructor,
            Text = request.Text.Trim(),
            RelatedQuestionNumber = request.RelatedQuestionNumber,
            RelatedOutcomeId = request.RelatedOutcomeId,
            Status = SuggestionStatus.Accepted,
            InstructorNote = Clean(request.InstructorNote),
            CreatedAt = DateTime.UtcNow,
            CreatedById = currentUser.UserId,
            ReviewedById = currentUser.UserId,
            ReviewedAt = DateTime.UtcNow
        };
        db.ImprovementSuggestions.Add(entity);
        await db.SaveChangesAsync(ct);

        var codes = await OutcomeCodesAsync(entity.ExamId, [entity.RelatedOutcomeId], ct);
        return ServiceResult<ImprovementSuggestionDto>.Ok(ToDto(entity, codes));
    }

    private async Task<ServiceResult<ImprovementSuggestionDto>> ReviewAsync(
        int examId, int suggestionId, Action<ImprovementSuggestion> apply, CancellationToken ct)
    {
        // Scoped by exam: the route's exam is the one the scope filter authorized.
        var entity = await db.ImprovementSuggestions.FirstOrDefaultAsync(s => s.Id == suggestionId && s.ExamId == examId, ct);
        if (entity is null)
        {
            return ServiceResult<ImprovementSuggestionDto>.Fail(ServiceErrorType.NotFound, "Öneri bulunamadı.");
        }

        var old = new { entity.Status, entity.Text, entity.InstructorNote };
        apply(entity);
        entity.ReviewedById = currentUser.UserId;
        entity.ReviewedAt = DateTime.UtcNow;
        audit.Record(AuditActions.ImprovementSuggestionReviewed, nameof(ImprovementSuggestion), entity.Id,
            oldValues: old, newValues: new { entity.Status, entity.Text, entity.InstructorNote, entity.ExamId });
        await db.SaveChangesAsync(ct);

        var codes = await OutcomeCodesAsync(entity.ExamId, [entity.RelatedOutcomeId], ct);
        return ServiceResult<ImprovementSuggestionDto>.Ok(ToDto(entity, codes));
    }

    /// <summary>Codes of the exam's outcome set (same source the suggestions were validated against); DB as fallback.</summary>
    private async Task<Dictionary<int, string>> OutcomeCodesAsync(int examId, IEnumerable<int?> ids, CancellationToken ct)
    {
        var list = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (list.Count == 0) return [];
        var outcomes = await data.GetOutcomesAsync(examId, ct);
        var codes = outcomes.IsSuccess
            ? outcomes.Value!.Where(o => list.Contains(o.Id)).ToDictionary(o => o.Id, o => o.Code)
            : [];
        var missing = list.Where(id => !codes.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            foreach (var o in await db.LearningOutcomes.AsNoTracking().Where(o => missing.Contains(o.Id)).ToListAsync(ct))
            {
                codes[o.Id] = o.Code;
            }
        }

        return codes;
    }

    private static ImprovementSuggestionDto ToDto(ImprovementSuggestion s, IReadOnlyDictionary<int, string> codes) => new(
        s.Id, s.ExamId, s.Source, s.Text, s.OriginalText, s.RelatedQuestionNumber, s.RelatedOutcomeId,
        s.RelatedOutcomeId is { } id && codes.TryGetValue(id, out var code) ? code : null,
        s.Metric, s.RelatedOption, s.CitedRate, s.Status, s.InstructorNote, s.Model, s.CreatedAt, s.ReviewedAt);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string BuildPrompt(AiExamAggregates a)
    {
        var data = new
        {
            sinif = new
            {
                katilimci = a.Participants,
                maksimumPuan = a.MaxScore,
                ortalama = a.AverageScore,
                medyan = a.MedianScore,
                standartSapma = a.StandardDeviation,
                basariOrani = a.ClassSuccessRate
            },
            sorular = a.IsClassic
                ? a.Questions.Select(q => (object)new { soru = q.Number, basariOrani = q.SuccessRate })
                : a.Questions.Select(q => (object)new
                {
                    soru = q.Number,
                    dogruSik = q.CorrectOptions,
                    basariOrani = q.SuccessRate,
                    bosOrani = q.EmptyRate,
                    enCokSecilenYanlisSik = q.MostChosenWrongOption,
                    enCokSecilenYanlisSikOrani = q.MostChosenWrongOptionRate,
                    yanlisSikOranlari = q.WrongOptionRates
                }),
            ciktilar = a.Outcomes.Select(o => new
            {
                kod = o.Code,
                aciklama = o.Description,
                sorular = o.QuestionNumbers,
                basariOrani = o.SuccessRate
            })
        };

        var examKind = a.IsClassic
            ? """
              Sınav açık uçlu (klasik) bir sınavdır; şık verisi yoktur. Bir sorunun basariOrani, o sorudan puanının
              en az yarısını alan katılımcıların yüzdesidir. Şıklara dayalı öneri yazma.
              """
            : "Sınav çoktan seçmelidir.";
        var wrongOptionRule = a.IsClassic
            ? string.Empty
            : "\n              * metric = \"WrongOptionRate\": questionNumber ve option zorunlu, citedRate = o şıkkın yanlisSikOranlari değeri.";

        return $"""
            Bir üniversite sınavının toplu (kimliksizleştirilmiş) başarı verileri aşağıdadır. Öğretim elemanına
            3–8 adet somut iyileştirme önerisi yaz (ör. düşük başarılı konuya daha fazla süre ayırmak, örnek soru
            çözümünü artırmak, çok sayıda öğrencinin aynı yanlış şıkkı seçtiği sorunun ifadesini incelemek).
            {examKind}
            Kurallar:
            - Tüm oranlar 0–100 arası yüzdedir (ör. 45.5 = %45,5). citedRate alanına veriyi AYNEN yaz; 0–1 arası oran yazma.
            - Her öneri tek bir ölçüte dayanmalı:
              * metric = "QuestionSuccessRate": questionNumber zorunlu, citedRate = o sorunun basariOrani.{wrongOptionRule}
              * metric = "OutcomeSuccessRate": outcomeCode zorunlu, citedRate = o çıktının basariOrani.
            - İsteğe bağlı olarak soru önerisine ilgili çıktı kodunu (outcomeCode) ekleyebilirsin; yalnızca verideki kodları kullan.
            - Veride olmayan soru, çıktı veya sayı uydurma. Metin Türkçe, 1–3 cümle olsun ve dayandığı oranı içersin.
            - Notları değiştirmeyi önerme; yalnızca öğretim ve ölçme iyileştirmesi öner.
            Veri:
            {AiJson.Serialize(data)}
            """;
    }

    private static readonly JsonObject Schema = AiJson.Obj(new JsonObject
    {
        ["suggestions"] = AiJson.Arr(AiJson.Obj(new JsonObject
        {
            ["text"] = AiJson.Str(),
            ["metric"] = AiJson.Str(false, SuggestionMetrics.QuestionSuccessRate, SuggestionMetrics.WrongOptionRate, SuggestionMetrics.OutcomeSuccessRate),
            ["questionNumber"] = AiJson.Int(nullable: true),
            ["outcomeCode"] = AiJson.Str(nullable: true),
            ["option"] = AiJson.Str(nullable: true),
            ["citedRate"] = AiJson.Num()
        }, "text", "metric", "citedRate"))
    }, "suggestions");

    internal sealed class ModelOutput
    {
        public List<ModelSuggestion>? Suggestions { get; set; }
    }

    internal sealed class ModelSuggestion
    {
        public string? Text { get; set; }
        public string? Metric { get; set; }
        public int? QuestionNumber { get; set; }
        public string? OutcomeCode { get; set; }
        public string? Option { get; set; }
        public decimal? CitedRate { get; set; }
    }
}
