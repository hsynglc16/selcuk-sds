using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

public interface ITermEvaluationService
{
    Task<ServiceResult<PlanTermEvaluationResponse>> EvaluateAsync(int offeringId, CancellationToken ct = default);
    Task<ServiceResult<(byte[] Content, string FileName)>> ExportExcelAsync(int offeringId, CancellationToken ct = default);
}

/// <summary>Term-end results computed from the offering's assessment plan (yönerge §3 weights, §5 Dönem sonu).</summary>
public sealed class TermEvaluationService(AppDbContext db, IAssessmentPlanService plans) : ITermEvaluationService
{
    public async Task<ServiceResult<PlanTermEvaluationResponse>> EvaluateAsync(int offeringId, CancellationToken ct = default)
    {
        var offering = await db.CourseOfferings.AsNoTracking()
            .Include(o => o.Course)
            .Include(o => o.Term)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return ServiceResult<PlanTermEvaluationResponse>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var core = await ComputeAsync(offering, ct);
        var previous = await PreviousTermsAsync(offering, ct);
        var versionNo = await VersionNoAsync(offering.LearningOutcomeSetId, ct);

        return ServiceResult<PlanTermEvaluationResponse>.Ok(new PlanTermEvaluationResponse(
            offering.Id,
            offering.Course.CourseCode,
            offering.Course.CourseName,
            offering.Term.AcademicYear,
            TermLabels.Season(offering.Term.Season),
            versionNo,
            core.Columns,
            core.Missing,
            core.Students.Count,
            core.ClassAverage,
            core.PassRate,
            core.Distribution,
            core.Students,
            previous,
            core.BonusMaxPoints));
    }

    public async Task<ServiceResult<(byte[] Content, string FileName)>> ExportExcelAsync(int offeringId, CancellationToken ct = default)
    {
        var result = await EvaluateAsync(offeringId, ct);
        if (!result.IsSuccess)
        {
            return ServiceResult<(byte[] Content, string FileName)>.Fail(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var eval = result.Value!;
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Dönem Değerlendirme");
        sheet.Cell(1, 1).Value = $"{eval.CourseCode} {eval.CourseName} — {eval.AcademicYear} {eval.Season} — Dönem Sonu Değerlendirme";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(2, 1).Value = $"Rapor tarihi: {DateTime.Now:dd.MM.yyyy HH:mm} — Plan: {string.Join(" | ", PlanText.Describe(eval.Components, eval.BonusMaxPoints))}";

        var columns = eval.Components.Where(c => c.ReplacesComponentId is null).ToList();
        var headers = new List<string> { "Öğrenci No", "Ad Soyad" };
        foreach (var c in eval.Components)
        {
            headers.Add(PlanText.ColumnLabel(c, eval.BonusMaxPoints));
        }

        var hasBonus = eval.Components.Any(c => c.Type == AssessmentComponentType.Bonus);
        if (hasBonus)
        {
            headers.Add("Eklenen Bonus");
        }

        headers.AddRange(["Dönem Sonu Puanı", "Harf Notu", "Durum"]);
        const int headerRow = 4;
        for (var i = 0; i < headers.Count; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = headers[i];
        }

        sheet.Range(headerRow, 1, headerRow, headers.Count).Style.Font.Bold = true;
        var row = headerRow + 1;
        foreach (var s in eval.Students)
        {
            sheet.Cell(row, 1).Value = s.StudentNumber;
            sheet.Cell(row, 2).Value = s.FullName;
            var col = 3;
            foreach (var c in eval.Components)
            {
                s.ComponentScores.TryGetValue(c.Id, out var v);
                sheet.Cell(row, col++).Value = v is null || v < 0 ? "Girmedi" : v.Value;
            }

            if (hasBonus)
            {
                sheet.Cell(row, col++).Value = s.BonusApplied;
            }

            sheet.Cell(row, col++).Value = s.TermScore;
            sheet.Cell(row, col++).Value = s.LetterGrade;
            sheet.Cell(row, col).Value = s.Status;
            row++;
        }

        row++;
        sheet.Cell(row, 1).Value = "Sınıf ortalaması";
        sheet.Cell(row++, 2).Value = eval.ClassAverage;
        sheet.Cell(row, 1).Value = "Geçme oranı (%)";
        sheet.Cell(row++, 2).Value = eval.PassRate;
        foreach (var d in eval.LetterGradeDistribution)
        {
            sheet.Cell(row, 1).Value = d.Letter;
            sheet.Cell(row++, 2).Value = d.Count;
        }

        sheet.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ServiceResult<(byte[] Content, string FileName)>.Ok((ms.ToArray(), $"{eval.CourseCode}_Donem_Degerlendirme.xlsx"));
    }

    private sealed record Core(
        List<TermComponentColumnDto> Columns,
        List<string> Missing,
        List<PlanTermStudentDto> Students,
        decimal ClassAverage,
        decimal PassRate,
        List<LetterGradeDistributionDto> Distribution,
        decimal BonusMaxPoints);

    private async Task<Core> ComputeAsync(CourseOffering offering, CancellationToken ct)
    {
        var plan = await plans.GetOrCreatePlanAsync(offering.Id, ct);
        var components = plan.Components.OrderBy(c => c.OrderNo).ToList();
        var ranges = GradingDefaults.Deserialize(plan.LetterGradeRangesJson);
        if (ranges.Count == 0)
        {
            ranges = GradingDefaults.LetterGradeRanges;
        }

        var exams = await db.Exams.AsNoTracking()
            .Include(e => e.Students)
            .Where(e => e.OfferingId == offering.Id)
            .ToListAsync(ct);
        var componentIds = components.Select(c => c.Id).ToList();
        var direct = await db.ComponentScores.AsNoTracking()
            .Where(s => componentIds.Contains(s.ComponentId))
            .ToListAsync(ct);

        // scores[componentId][studentNo] = score (-1 / null = absent)
        var scores = new Dictionary<int, Dictionary<string, decimal?>>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var columns = new List<TermComponentColumnDto>();
        var missing = new List<string>();

        foreach (var c in components)
        {
            var map = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);
            bool complete;
            if (AssessmentPlanService.ExamTypeOf(c.Type) is ExamType examType)
            {
                var exam = exams.FirstOrDefault(e => e.ExamType == examType);
                complete = exam?.IsCompleted == true;
                foreach (var s in exam?.Students ?? [])
                {
                    var no = s.StudentNumber.Trim();
                    var value = s.FinalExamScore ?? s.RawScore;
                    map[no] = value is < 0m ? null : value;
                    names.TryAdd(no, s.FullName);
                }
            }
            else
            {
                var rows = direct.Where(d => d.ComponentId == c.Id).ToList();
                complete = rows.Any(r => r.Score is not null);
                foreach (var r in rows)
                {
                    map[r.StudentNumber.Trim()] = r.Score;
                    names.TryAdd(r.StudentNumber.Trim(), r.FullName);
                }
            }

            // A replacing component (Bütünleme) and the bonus are optional for completeness.
            if (!complete && c.ReplacesComponentId is null && c.Type != AssessmentComponentType.Bonus)
            {
                missing.Add(c.Name);
            }

            scores[c.Id] = map;
            columns.Add(new TermComponentColumnDto(c.Id, c.Name, c.Type, c.Weight, c.ReplacesComponentId, complete,
                c.ParentComponentId, c.GroupWeight));
        }

        var calcComponents = components.Select(c => new CalcComponent(c.Id, c.Weight, c.ReplacesComponentId,
            c.ParentComponentId, c.GroupWeight, c.Type == AssessmentComponentType.Bonus)).ToList();
        var students = new List<PlanTermStudentDto>();
        foreach (var no in names.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            var perComponent = components.ToDictionary(
                c => c.Id,
                c => scores[c.Id].TryGetValue(no, out var v) ? v : null);
            var result = TermScoreCalculator.Calculate(calcComponents, new CalcStudent(no, perComponent), ranges, plan.BonusMaxPoints);
            students.Add(new PlanTermStudentDto(no, names[no], perComponent, result.AbsentComponentIds,
                result.ReplacedComponentIds, result.TermScore, result.LetterGrade, result.Status,
                result.GroupScores, result.BonusApplied));
        }

        var total = students.Count;
        var average = total > 0 ? Math.Round(students.Average(s => s.TermScore), 2, MidpointRounding.AwayFromZero) : 0m;
        var passed = students.Count(s => s.LetterGrade != "FF");
        var passRate = total > 0 ? Math.Round(passed * 100m / total, 2, MidpointRounding.AwayFromZero) : 0m;
        var distribution = ranges.Select(r =>
        {
            var count = students.Count(s => string.Equals(s.LetterGrade, r.Letter, StringComparison.OrdinalIgnoreCase));
            var pct = total > 0 ? Math.Round(count * 100m / total, 2, MidpointRounding.AwayFromZero) : 0m;
            return new LetterGradeDistributionDto(r.Letter, r.Min, r.Max, count, pct);
        }).ToList();

        return new Core(columns, missing, students, average, passRate, distribution, plan.BonusMaxPoints);
    }

    /// <summary>Same course in other terms that already have results (yönerge §5: önceki dönemlerle karşılaştırma).</summary>
    private async Task<List<PreviousTermSummaryDto>> PreviousTermsAsync(CourseOffering offering, CancellationToken ct)
    {
        var others = await db.CourseOfferings.AsNoTracking()
            .Include(o => o.Course)
            .Include(o => o.Term)
            .Where(o => o.CourseId == offering.CourseId && o.Id != offering.Id && db.Exams.Any(e => e.OfferingId == o.Id))
            .ToListAsync(ct);

        var currentVersion = await VersionNoAsync(offering.LearningOutcomeSetId, ct);
        var result = new List<PreviousTermSummaryDto>();
        foreach (var other in others
                     .OrderByDescending(o => o.Term.AcademicYear)
                     .ThenByDescending(o => o.Term.Season))
        {
            var core = await ComputeAsync(other, ct);
            if (core.Students.Count == 0)
            {
                continue;
            }

            var version = await VersionNoAsync(other.LearningOutcomeSetId, ct);
            result.Add(new PreviousTermSummaryDto(other.Id, other.Term.AcademicYear, TermLabels.Season(other.Term.Season),
                core.Students.Count, core.ClassAverage, core.PassRate, version, version != currentVersion));
        }

        return result;
    }

    private async Task<int?> VersionNoAsync(int? setId, CancellationToken ct) =>
        setId is null
            ? null
            : await db.LearningOutcomeSets.AsNoTracking().Where(s => s.Id == setId).Select(s => (int?)s.VersionNo).FirstOrDefaultAsync(ct);
}
