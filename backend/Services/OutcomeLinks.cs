using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SelcukSDS.Api.Contracts;

namespace SelcukSDS.Api.Services;

/// <summary>
/// Question–outcome links (yönerge §4): relation (primary/secondary) and point share per question.
/// A question's shares over all outcomes sum to at most 100 so overall success never counts a point twice.
/// </summary>
public static class OutcomeLinks
{
    private sealed record StoredLink(
        [property: JsonPropertyName("relation")] OutcomeRelation Relation,
        [property: JsonPropertyName("share")] decimal Share);

    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    public static Dictionary<int, (OutcomeRelation Relation, decimal Share)> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        var raw = JsonSerializer.Deserialize<Dictionary<string, StoredLink>>(json, Options) ?? [];
        return raw
            .Where(kv => int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            .ToDictionary(kv => int.Parse(kv.Key, CultureInfo.InvariantCulture), kv => (kv.Value.Relation, kv.Value.Share));
    }

    public static string? Serialize(IEnumerable<QuestionLinkInput>? links, IReadOnlyCollection<int> mappedQuestions)
    {
        if (links is null) return null;
        var dict = links
            .Where(l => mappedQuestions.Contains(l.QuestionNumber))
            .GroupBy(l => l.QuestionNumber)
            .ToDictionary(g => g.Key.ToString(CultureInfo.InvariantCulture), g => new StoredLink(g.Last().Relation, g.Last().Share));
        return dict.Count == 0 ? null : JsonSerializer.Serialize(dict, Options);
    }

    /// <summary>
    /// Validates a whole mapping request: per question the explicit shares may not exceed 100.
    /// Returns an error message or null.
    /// </summary>
    public static string? Validate(IReadOnlyList<OutcomeMappingInput> mappings)
    {
        var totals = new Dictionary<int, decimal>();
        foreach (var m in mappings)
        {
            foreach (var l in m.QuestionLinks ?? [])
            {
                if (!m.MappedQuestionNumbers.Contains(l.QuestionNumber)) continue;
                totals[l.QuestionNumber] = totals.GetValueOrDefault(l.QuestionNumber) + l.Share;
            }
        }

        var over = totals.Where(kv => kv.Value > 100.0001m).Select(kv => $"S{kv.Key} (%{kv.Value:0.##})").ToList();
        return over.Count == 0
            ? null
            : $"Bir sorunun öğrenme çıktılarına dağıtılan puan payları toplamı %100'ü aşamaz: {string.Join(", ", over)}.";
    }

    /// <summary>
    /// Resolves effective links for every outcome: an explicit share is used as given; a question without one gets
    /// an equal split of the points left after explicit shares among the outcomes that have no explicit share for it.
    /// </summary>
    public static Dictionary<int, List<QuestionLinkDto>> Resolve(
        IReadOnlyList<(int OutcomeId, IReadOnlyList<int> Questions, string? LinksJson)> outcomes)
    {
        var parsed = outcomes.ToDictionary(o => o.OutcomeId, o => Parse(o.LinksJson));
        var byQuestion = outcomes
            .SelectMany(o => o.Questions.Distinct().Select(q => (q, o.OutcomeId)))
            .GroupBy(x => x.q)
            .ToDictionary(g => g.Key, g => g.Select(x => x.OutcomeId).ToList());

        var result = outcomes.ToDictionary(o => o.OutcomeId, _ => new List<QuestionLinkDto>());
        foreach (var (q, outcomeIds) in byQuestion)
        {
            var explicitSum = outcomeIds.Sum(id => parsed[id].TryGetValue(q, out var l) ? l.Share : 0m);
            var implicitIds = outcomeIds.Where(id => !parsed[id].ContainsKey(q)).ToList();
            var defaultShare = implicitIds.Count == 0
                ? 0m
                : Math.Round(Math.Max(0m, 100m - explicitSum) / implicitIds.Count, 2, MidpointRounding.AwayFromZero);
            foreach (var id in outcomeIds)
            {
                result[id].Add(parsed[id].TryGetValue(q, out var l)
                    ? new QuestionLinkDto(q, l.Relation, l.Share, false)
                    : new QuestionLinkDto(q, OutcomeRelation.Primary, defaultShare, true));
            }
        }

        foreach (var list in result.Values) list.Sort((a, b) => a.QuestionNumber.CompareTo(b.QuestionNumber));
        return result;
    }
}
