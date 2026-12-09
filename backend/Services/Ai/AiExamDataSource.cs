using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Ai;

public sealed record AiOutcome(int Id, string Code, string Description, IReadOnlyList<int> MappedQuestionNumbers);

/// <summary>Per-question aggregate; rates are percentages 0–100 with 2 decimals, exactly as the analysis page shows them.</summary>
public sealed record AiQuestionAggregate(
    int Number,
    string CorrectOptions,
    decimal SuccessRate,
    decimal EmptyRate,
    string? MostChosenWrongOption,
    decimal? MostChosenWrongOptionRate,
    IReadOnlyDictionary<string, decimal> WrongOptionRates);

public sealed record AiOutcomeAggregate(int Id, string Code, string Description, IReadOnlyList<int> QuestionNumbers, decimal SuccessRate);

/// <summary>De-identified exam aggregates: no names, student numbers or per-student rows.</summary>
public sealed record AiExamAggregates(
    int QuestionCount,
    int Participants,
    decimal MaxScore,
    decimal AverageScore,
    decimal MedianScore,
    decimal StandardDeviation,
    decimal ClassSuccessRate,
    IReadOnlyList<AiQuestionAggregate> Questions,
    IReadOnlyList<AiOutcomeAggregate> Outcomes,
    bool IsClassic = false)
{
    /// <summary>
    /// Builds aggregates from the analysis report. Student rows are dropped. Outcomes without mapped questions are
    /// left out: their 0 % is an artifact, not a result. A classic (open-ended) exam has no options, so its option
    /// fields stay empty instead of carrying the analysis' placeholder key.
    /// </summary>
    public static AiExamAggregates From(ExamAnalysisResponse analysis, IReadOnlyList<AiOutcome> outcomes, bool isClassic = false)
    {
        var codes = outcomes.ToDictionary(o => o.Id, o => o.Code);
        var questions = analysis.Questions.Select(q =>
        {
            if (isClassic)
            {
                return new AiQuestionAggregate(q.QuestionNumber, string.Empty, q.AccuracyRate, 0m, null, null,
                    new Dictionary<string, decimal>());
            }

            var answered = q.CorrectCount + q.IncorrectCount + q.EmptyCount;
            var emptyRate = answered > 0
                ? Math.Round(q.EmptyCount * 100m / answered, 2, MidpointRounding.AwayFromZero)
                : 0m;
            var wrong = q.OptionDistribution
                .Where(o => !o.IsCorrect && o.Option != "Boş" && o.Count > 0)
                .ToDictionary(o => o.Option, o => o.Percentage);
            var top = q.OptionDistribution
                .Where(o => !o.IsCorrect && o.Option != "Boş" && o.Count > 0)
                .OrderByDescending(o => o.Count).ThenBy(o => o.Option, StringComparer.Ordinal)
                .FirstOrDefault();
            return new AiQuestionAggregate(q.QuestionNumber, q.CorrectOptions, q.AccuracyRate, emptyRate,
                top?.Option, top?.Percentage, wrong);
        }).ToList();

        var outcomeAggregates = analysis.LearningOutcomes
            .Where(o => o.MappedQuestionNumbers.Count > 0 && codes.ContainsKey(o.Id))
            .Select(o => new AiOutcomeAggregate(o.Id, codes[o.Id], o.Description, o.MappedQuestionNumbers, o.SuccessRate))
            .ToList();

        return new AiExamAggregates(analysis.QuestionCount, analysis.ParticipatedStudents, analysis.MaxScore,
            analysis.AverageScore, analysis.MedianScore, analysis.StandardDeviation, analysis.SuccessRate,
            questions, outcomeAggregates, isClassic);
    }
}

/// <summary>Exam data the AI features need, read through the scoring service's public API.</summary>
public interface IAiExamDataSource
{
    Task<ServiceResult<IReadOnlyList<AiOutcome>>> GetOutcomesAsync(int examId, CancellationToken ct);
    Task<ServiceResult<AiExamAggregates>> GetAggregatesAsync(int examId, CancellationToken ct);
}

public sealed class AiExamDataSource(IScoringService scoring, AppDbContext db) : IAiExamDataSource
{
    public async Task<ServiceResult<IReadOnlyList<AiOutcome>>> GetOutcomesAsync(int examId, CancellationToken ct)
    {
        var result = await scoring.GetLearningOutcomesAsync(examId, ct);
        if (!result.IsSuccess)
        {
            return ServiceResult<IReadOnlyList<AiOutcome>>.Fail(result.ErrorType!.Value, result.Error!, result.Code);
        }

        return ServiceResult<IReadOnlyList<AiOutcome>>.Ok(
            result.Value!.Select(o => new AiOutcome(o.Id, o.Code, o.Description, o.MappedQuestionNumbers)).ToList());
    }

    public async Task<ServiceResult<AiExamAggregates>> GetAggregatesAsync(int examId, CancellationToken ct)
    {
        var evaluationType = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => (EvaluationType?)e.EvaluationType).FirstOrDefaultAsync(ct);
        if (evaluationType is null)
        {
            return ServiceResult<AiExamAggregates>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var isClassic = evaluationType == EvaluationType.OpenEnded;

        // A multiple-choice analysis falls back to "A" as the correct option when no key exists, which would give
        // meaningless rates. Classic exams have no key: their rates come from the entered per-question points.
        if (!isClassic && !await db.ExamQuestions.AsNoTracking().AnyAsync(q => q.ExamId == examId, ct))
        {
            return ServiceResult<AiExamAggregates>.Fail(ServiceErrorType.Validation,
                "Önce cevap anahtarını kaydedin; öneriler gerçek analiz verisine dayanmalıdır.");
        }

        var outcomes = await GetOutcomesAsync(examId, ct);
        if (!outcomes.IsSuccess)
        {
            return ServiceResult<AiExamAggregates>.Fail(outcomes.ErrorType!.Value, outcomes.Error!, outcomes.Code);
        }

        var analysis = await scoring.GetExamAnalysisAsync(examId, ct: ct);
        if (!analysis.IsSuccess)
        {
            return ServiceResult<AiExamAggregates>.Fail(analysis.ErrorType!.Value, analysis.Error!, analysis.Code);
        }

        if (analysis.Value!.ParticipatedStudents == 0)
        {
            return ServiceResult<AiExamAggregates>.Fail(ServiceErrorType.Validation,
                "Sınava katılan öğrenci yok; öneri üretmek için önce notları hesaplayın.");
        }

        return ServiceResult<AiExamAggregates>.Ok(AiExamAggregates.From(analysis.Value, outcomes.Value!, isClassic));
    }
}
