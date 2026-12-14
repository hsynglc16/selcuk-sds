using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Assessment;

namespace SelcukSDS.Api.Services.Reports;

public interface IReportService
{
    Task<ServiceResult<ReportDocument>> ExamReportAsync(int examId, bool showStudentIdentities = false, CancellationToken ct = default);
    Task<ServiceResult<ReportDocument>> TermReportAsync(int offeringId, CancellationToken ct = default);
    Task<ServiceResult<ReportDocument>> DepartmentReportAsync(int departmentId, int termId, CancellationToken ct = default);
    Task<ServiceResult<ReportDocument>> FacultyReportAsync(int termId, CancellationToken ct = default);
    byte[] ToExcel(ReportDocument report);
}

/// <summary>Builds the institutional reports of yönerge §5 from the same services the screens use.</summary>
public sealed class ReportService(AppDbContext db, IScoringService scoring, ITermEvaluationService termEvaluation) : IReportService
{
    private static readonly CultureInfo Tr = new("tr-TR");

    private static string N(decimal value) => value.ToString("0.##", Tr);

    public static string StatusLabel(ReportStatus status) => status switch
    {
        ReportStatus.Submitted => "Bölüm Başkanlığına gönderildi",
        ReportStatus.RevisionRequested => "Revizyon istendi",
        _ => "Taslak (resmî rapor değildir)"
    };

    private static string ExamTypeLabel(ExamType type) => type switch
    {
        ExamType.Midterm => "Ara sınav (Vize)",
        ExamType.Final => "Final",
        ExamType.Makeup => "Bütünleme",
        _ => type.ToString()
    };

    private async Task<CourseOffering?> LoadOfferingAsync(int offeringId, CancellationToken ct) =>
        await db.CourseOfferings.AsNoTracking()
            .Include(o => o.Course).ThenInclude(c => c.Department)
            .Include(o => o.Term)
            .Include(o => o.Staff).ThenInclude(s => s.User)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);

    private static List<ReportField> OfferingHeader(CourseOffering o, string? examType)
    {
        var header = new List<ReportField>
        {
            new("Akademik yıl", o.Term.AcademicYear),
            new("Dönem", TermLabels.Season(o.Term.Season)),
            new("Bölüm", o.Course.Department.Name),
            new("Ders", $"{o.Course.CourseCode} {o.Course.CourseName}"),
            new("Öğretim elemanı", string.Join(", ", o.Staff.Where(s => s.Role == StaffRole.Responsible).Select(s => s.User.FullName))),
        };
        var assistants = o.Staff.Where(s => s.Role == StaffRole.Assistant).Select(s => s.User.FullName).ToList();
        if (assistants.Count > 0)
        {
            header.Add(new ReportField("Yardımcı öğretim elemanı", string.Join(", ", assistants)));
        }

        if (examType is not null)
        {
            header.Add(new ReportField("Sınav türü", examType));
        }

        header.Add(new ReportField("Rapor tarihi", DateTime.Now.ToString("dd.MM.yyyy HH:mm", Tr)));
        return header;
    }

    public const string ResponsibleSignerRole = "Dersin sorumlu öğretim elemanı";

    /// <summary>Signers of a course report: every responsible instructor; a blank line when none is assigned.</summary>
    private static IReadOnlyList<ReportSigner> OfferingSigners(CourseOffering o)
    {
        var signers = o.Staff.Where(s => s.Role == StaffRole.Responsible)
            .OrderBy(s => s.User.FullName, StringComparer.Create(Tr, false))
            .Select(s => new ReportSigner(ResponsibleSignerRole, s.User.Title, s.User.FullName))
            .ToList();
        return signers.Count > 0 ? signers : [new ReportSigner(ResponsibleSignerRole, null, string.Empty)];
    }

    /// <summary>Signers of an institutional report: current holders of the role; a blank line when the post is empty.</summary>
    private async Task<IReadOnlyList<ReportSigner>> InstitutionalSignersAsync(OrgRole role, int? departmentId, string label, CancellationToken ct)
    {
        var holders = await db.UserRoleAssignments.AsNoTracking()
            .Where(r => r.Role == role && r.RevokedAt == null && r.User.IsActive && (departmentId == null || r.DepartmentId == departmentId))
            .Select(r => new { r.User.Title, r.User.FullName })
            .Distinct()
            .ToListAsync(ct);
        var signers = holders
            .OrderBy(h => h.FullName, StringComparer.Create(Tr, false))
            .Select(h => new ReportSigner(label, h.Title, h.FullName))
            .ToList();
        return signers.Count > 0 ? signers : [new ReportSigner(label, null, string.Empty)];
    }

    public const string AnonymousScoresHeading = "Öğrenci puanları (kimlikler gizlenmiştir)";
    public const string IdentifiedScoresHeading = "Öğrenci puanları";

    /// <param name="showStudentIdentities">
    /// The score list carries student number and name instead of "Öğrenci 1, 2…". Callers are already allowed to see
    /// identities (the term report lists them for the same scope); the anonymous list stays the default.
    /// </param>
    public async Task<ServiceResult<ReportDocument>> ExamReportAsync(int examId, bool showStudentIdentities = false, CancellationToken ct = default)
    {
        var analysis = await scoring.GetExamAnalysisAsync(examId, null, null, ct);
        if (!analysis.IsSuccess)
        {
            return ServiceResult<ReportDocument>.Fail(analysis.ErrorType!.Value, analysis.Error!, analysis.Code);
        }

        var a = analysis.Value!;
        var offering = await LoadOfferingAsync(a.OfferingId, ct);
        if (offering is null)
        {
            return ServiceResult<ReportDocument>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var sections = new List<ReportSection>
        {
            new("Sınıf geneli", Fields:
            [
                new("Öğrenci sayısı / katılım", $"{a.TotalStudents} / {a.ParticipatedStudents}"),
                new("Ortalama", N(a.AverageScore)),
                new("Medyan", N(a.MedianScore)),
                new("Standart sapma", N(a.StandardDeviation)),
                new("En düşük / en yüksek", $"{N(a.MinScore)} / {N(a.MaxScoreAchieved)}"),
                new($"Başarı oranı (%) — eşik %{N(a.PassThreshold)}", N(a.SuccessRate)),
            ]),
            new("Puan dağılımı", Table: new ReportTable(
                ["Aralık", "Öğrenci", "%"],
                a.Histogram.Select(h => (IReadOnlyList<string>)[h.Label, h.Count.ToString(Tr), N(h.Percentage)]).ToList())),
            new("Soru bazlı analiz", Table: new ReportTable(
                ["Soru", "Puan", "Doğru cevap", "Doğru", "Yanlış", "Boş", "Başarı (%)", "Güçlük (p)", "Ayırt edicilik (D)", "Yorum"],
                a.Questions.Select(q => (IReadOnlyList<string>)
                [
                    $"S{q.QuestionNumber}", N(q.PointValue), q.CorrectOptions, q.CorrectCount.ToString(Tr),
                    q.IncorrectCount.ToString(Tr), q.EmptyCount.ToString(Tr), N(q.AccuracyRate),
                    q.DifficultyIndex is { } p ? p.ToString("0.00", Tr) : "—",
                    q.DiscriminationIndex is { } d ? d.ToString("0.00", Tr) : "—",
                    q.ItemQuality ?? "—"
                ]).ToList())),
        };

        if (a.LearningOutcomes.Count > 0)
        {
            sections.Add(new ReportSection($"Öğrenme çıktısı başarıları (ulaşma eşiği %{N(a.OutcomeSuccessThreshold)})", Table: new ReportTable(
                ["Çıktı", "Ölçen sorular", "Başarı (%)", "Durum"],
                a.LearningOutcomes.Select(lo => (IReadOnlyList<string>)
                [
                    lo.Description,
                    lo.MappedQuestionNumbers.Count == 0 ? "—" : string.Join(", ", lo.MappedQuestionNumbers.Select(q => $"S{q}")),
                    lo.MappedQuestionNumbers.Count == 0 ? "Ölçülmedi / Yetersiz veri" : N(lo.SuccessRate),
                    lo.Achieved switch { true => "Ulaşıldı", false => "Ulaşılamadı", _ => "—" }
                ]).ToList())));
        }

        var workflow = await db.CourseReports.AsNoTracking().FirstOrDefaultAsync(r => r.OfferingId == a.OfferingId && r.ExamId == examId, ct);

        // Madde 10: sınavın tamamını kapsayan genel değerlendirme (öğretim elemanının onayladığı metin).
        sections.Insert(0, new ReportSection("Sınavın genel değerlendirmesi", Paragraphs:
            string.IsNullOrWhiteSpace(workflow?.GeneralEvaluation)
                ? ["Genel değerlendirme henüz yazılmadı."]
                : workflow.GeneralEvaluation.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

        // Madde 6: yüksek / orta / düşük başarı düzeyini temsil eden öğrenci kağıtları (sayılar öğretim elemanınca seçilir).
        var samples = SampleSelector.Select(a.Students,
            workflow?.HighSampleCount ?? 2, workflow?.MiddleSampleCount ?? 2, workflow?.LowSampleCount ?? 2);
        if (samples.Count > 0)
        {
            sections.Add(new ReportSection("Başarı düzeyine göre örnek öğrenci kağıtları", Table: new ReportTable(
                ["Grup", "Öğrenci", "Kitapçık", "Puan", "Doğru", "Yanlış", "Boş"],
                samples.Select((x, i) => (IReadOnlyList<string>)
                [
                    SampleSelector.Label(x.Group), SampleSelector.MaskNumber(x.Student.StudentNumber),
                    x.Student.BookletType ?? "—", N(x.Student.FinalExamScore),
                    x.Student.CorrectCount.ToString(Tr), x.Student.IncorrectCount.ToString(Tr), x.Student.EmptyCount.ToString(Tr)
                ]).ToList())));

            foreach (var (group, student) in samples)
            {
                sections.Add(new ReportSection(
                    $"{SampleSelector.Label(group)} — {SampleSelector.MaskNumber(student.StudentNumber)} (puan {N(student.FinalExamScore)})",
                    Table: new ReportTable(
                        ["Soru", "Öğrencinin cevabı", "Doğru cevap", "Sonuç", "Puan"],
                        student.Answers.Select(ans => (IReadOnlyList<string>)
                        [
                            $"S{ans.QuestionNumber}", ans.GivenAnswer, ans.CorrectOptions,
                            ans.IsCancelled ? "İptal" : ans.IsCorrect ? "Doğru" : ans.IsEmpty ? "Boş" : "Yanlış",
                            $"{N(ans.EarnedPoints)} / {N(ans.MaxPoints)}"
                        ]).ToList())));
            }
        }

        // Aggregate report: student identities are hidden by default (yönerge §5 Öğrenci bazlı).
        var scored = a.Students
            .Where(s => s.FinalExamScore >= 0m)
            .OrderByDescending(s => s.FinalExamScore)
            .ToList();
        sections.Add(showStudentIdentities
            ? new ReportSection(IdentifiedScoresHeading, Table: new ReportTable(["Sıra", "Öğrenci No", "Ad Soyad", "Puan"],
                scored.Select((s, i) => (IReadOnlyList<string>)[(i + 1).ToString(Tr), s.StudentNumber, s.FullName, N(s.FinalExamScore)]).ToList()))
            : new ReportSection(AnonymousScoresHeading, Table: new ReportTable(["Öğrenci", "Puan"],
                scored.Select((s, i) => (IReadOnlyList<string>)[$"Öğrenci {i + 1}", N(s.FinalExamScore)]).ToList())));

        var title = $"Sınav Başarı Analiz Raporu — {ExamTypeLabel(a.ExamType)}";
        var header = OfferingHeader(offering, ExamTypeLabel(a.ExamType));
        header.Add(new ReportField("Rapor durumu", StatusLabel(workflow?.Status ?? ReportStatus.Draft)));
        return ServiceResult<ReportDocument>.Ok(new ReportDocument(title, header, sections,
            $"{offering.Course.CourseCode}_{a.ExamType}_Sinav_Raporu{(showStudentIdentities ? "_Kimlikli" : "")}", OfferingSigners(offering)));
    }

    public async Task<ServiceResult<ReportDocument>> TermReportAsync(int offeringId, CancellationToken ct = default)
    {
        var result = await termEvaluation.EvaluateAsync(offeringId, ct);
        if (!result.IsSuccess)
        {
            return ServiceResult<ReportDocument>.Fail(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var e = result.Value!;
        var offering = (await LoadOfferingAsync(offeringId, ct))!;
        var columns = new List<string> { "Öğrenci No", "Ad Soyad" };
        columns.AddRange(e.Components.Select(c => PlanText.ColumnLabel(c, e.BonusMaxPoints)));
        var hasBonus = e.Components.Any(c => c.Type == AssessmentComponentType.Bonus);
        if (hasBonus)
        {
            columns.Add("Eklenen bonus");
        }

        columns.AddRange(["Dönem puanı", "Harf", "Durum"]);

        var rows = e.Students.Select(s =>
        {
            var row = new List<string> { s.StudentNumber, s.FullName };
            foreach (var c in e.Components)
            {
                s.ComponentScores.TryGetValue(c.Id, out var v);
                row.Add(v is null or < 0m ? (c.ReplacesComponentId is null && c.Type != AssessmentComponentType.Bonus ? "Girmedi" : "—") : N(v.Value));
            }

            if (hasBonus)
            {
                row.Add(N(s.BonusApplied));
            }

            row.AddRange([N(s.TermScore), s.LetterGrade, s.Status]);
            return (IReadOnlyList<string>)row;
        }).ToList();

        var sections = new List<ReportSection>
        {
            new("Değerlendirme planı", Paragraphs: PlanText.Describe(e.Components, e.BonusMaxPoints)),
            new("Özet", Fields:
            [
                new("Öğrenci sayısı", e.TotalStudents.ToString(Tr)),
                new("Sınıf ortalaması", N(e.ClassAverage)),
                new("Geçme oranı (%)", N(e.PassRate)),
            ]),
            new("Harf notu dağılımı", Table: new ReportTable(["Harf", "Aralık", "Öğrenci", "%"],
                e.LetterGradeDistribution.Select(d => (IReadOnlyList<string>)[d.Letter, $"{d.Min}–{d.Max}", d.Count.ToString(Tr), N(d.Percentage)]).ToList())),
            new("Öğrenci bazlı dönem sonu notları", Table: new ReportTable(columns, rows)),
        };

        if (e.MissingComponents.Count > 0)
        {
            sections.Insert(0, new ReportSection("Uyarı", Paragraphs: [$"Tamamlanmamış bileşenler: {string.Join(", ", e.MissingComponents)} (0 olarak hesaplandı)."]));
        }

        if (e.PreviousTerms.Count > 0)
        {
            sections.Add(new ReportSection("Önceki dönemlerle karşılaştırma", Table: new ReportTable(
                ["Dönem", "Öğrenci", "Ortalama", "Geçme (%)", "Çıktı sürümü"],
                e.PreviousTerms.Select(p => (IReadOnlyList<string>)
                [
                    $"{p.AcademicYear} {p.Season}", p.StudentCount.ToString(Tr), N(p.ClassAverage), N(p.PassRate),
                    (p.OutcomeSetVersionNo is null ? "—" : $"v{p.OutcomeSetVersionNo}") + (p.OutcomeSetDiffers ? " (çıktı tanımları farklı)" : "")
                ]).ToList())));
        }

        var termWorkflow = await db.CourseReports.AsNoTracking().FirstOrDefaultAsync(r => r.OfferingId == offeringId && r.ExamId == null, ct);
        if (!string.IsNullOrWhiteSpace(termWorkflow?.GeneralEvaluation))
        {
            sections.Insert(0, new ReportSection("Öğretim elemanının dönem sonu değerlendirmesi",
                Paragraphs: termWorkflow.GeneralEvaluation.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        }

        var termHeader = OfferingHeader(offering, null);
        termHeader.Add(new ReportField("Rapor durumu", StatusLabel(termWorkflow?.Status ?? ReportStatus.Draft)));
        return ServiceResult<ReportDocument>.Ok(new ReportDocument("Dönem Sonu Değerlendirme Raporu", termHeader, sections,
            $"{offering.Course.CourseCode}_Donem_Raporu", OfferingSigners(offering)));
    }

    private sealed record OfferingSummary(CourseOffering Offering, int Exams, int CompletedExams, int? Students, decimal? Average, decimal? PassRate, bool PlanComplete, bool Submitted = false);

    private async Task<List<OfferingSummary>> SummariesAsync(IQueryable<CourseOffering> query, CancellationToken ct)
    {
        var offerings = await query
            .Include(o => o.Course).ThenInclude(c => c.Department)
            .Include(o => o.Term)
            .Include(o => o.Staff).ThenInclude(s => s.User)
            .OrderBy(o => o.Course.CourseCode)
            .ToListAsync(ct);
        var ids = offerings.Select(o => o.Id).ToList();
        var exams = await db.Exams.AsNoTracking().Where(e => ids.Contains(e.OfferingId))
            .Select(e => new { e.OfferingId, e.IsCompleted }).ToListAsync(ct);
        // Madde 11: toplu raporlara yalnızca öğretim elemanının Bölüm Başkanlığına gönderdiği dönem sonu sonuçları girer.
        var submitted = (await db.CourseReports.AsNoTracking()
            .Where(r => ids.Contains(r.OfferingId) && r.ExamId == null && r.Status == ReportStatus.Submitted)
            .Select(r => r.OfferingId).ToListAsync(ct)).ToHashSet();

        var list = new List<OfferingSummary>();
        foreach (var o in offerings)
        {
            var mine = exams.Where(e => e.OfferingId == o.Id).ToList();
            int? students = null;
            decimal? average = null, pass = null;
            var complete = false;
            var isSubmitted = submitted.Contains(o.Id);
            if (mine.Count > 0 && isSubmitted)
            {
                var eval = await termEvaluation.EvaluateAsync(o.Id, ct);
                if (eval.IsSuccess && eval.Value!.TotalStudents > 0)
                {
                    students = eval.Value.TotalStudents;
                    average = eval.Value.ClassAverage;
                    pass = eval.Value.PassRate;
                    complete = eval.Value.MissingComponents.Count == 0;
                }
            }

            list.Add(new OfferingSummary(o, mine.Count, mine.Count(e => e.IsCompleted), students, average, pass, complete, isSubmitted));
        }

        return list;
    }

    public async Task<ServiceResult<ReportDocument>> DepartmentReportAsync(int departmentId, int termId, CancellationToken ct = default)
    {
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct);
        if (department is null || term is null)
        {
            return ServiceResult<ReportDocument>.Fail(ServiceErrorType.NotFound, "Bölüm veya dönem bulunamadı.");
        }

        var summaries = await SummariesAsync(
            db.CourseOfferings.AsNoTracking().Where(o => o.TermId == termId && o.Course.DepartmentId == departmentId), ct);
        var withResults = summaries.Where(s => s.Average is not null).ToList();
        var sections = new List<ReportSection>
        {
            new("Özet", Fields:
            [
                new("Açılan ders", summaries.Count.ToString(Tr)),
                new("Değerlendirmesi tamamlanan ders", summaries.Count(s => s.PlanComplete).ToString(Tr)),
                new("Sonucu olan derslerin ortalaması", withResults.Count == 0 ? "—" : N(Math.Round(withResults.Average(s => s.Average!.Value), 2))),
                new("Ortalama geçme oranı (%)", withResults.Count == 0 ? "—" : N(Math.Round(withResults.Average(s => s.PassRate!.Value), 2))),
            ]),
            new("Ders bazında değerlendirme durumu", Table: new ReportTable(
                ["Ders", "Öğretim elemanı", "Sınav (tamamlanan/toplam)", "Öğrenci", "Ortalama", "Geçme (%)", "Durum"],
                summaries.Select(s => (IReadOnlyList<string>)
                [
                    $"{s.Offering.Course.CourseCode} {s.Offering.Course.CourseName}",
                    string.Join(", ", s.Offering.Staff.Where(x => x.Role == StaffRole.Responsible).Select(x => x.User.FullName)),
                    $"{s.CompletedExams}/{s.Exams}",
                    s.Students?.ToString(Tr) ?? "—",
                    s.Average is null ? "—" : N(s.Average.Value),
                    s.PassRate is null ? "—" : N(s.PassRate.Value),
                    s.Submitted ? (s.PlanComplete ? "Rapor gönderildi" : "Gönderildi (eksik bileşen var)") : s.Exams == 0 ? "Başlamadı" : "Rapor gönderilmedi"
                ]).ToList())),
            new("Not", Paragraphs: ["Ortalama ve geçme oranları yalnızca öğretim elemanının Bölüm Başkanlığına gönderdiği dönem sonu raporlarından hesaplanır; taslak raporlar dahil edilmez."]),
        };

        var header = new List<ReportField>
        {
            new("Akademik yıl", term.AcademicYear),
            new("Dönem", TermLabels.Season(term.Season)),
            new("Bölüm", department.Name),
            new("Rapor tarihi", DateTime.Now.ToString("dd.MM.yyyy HH:mm", Tr)),
        };
        return ServiceResult<ReportDocument>.Ok(new ReportDocument("Bölüm Değerlendirme Raporu", header, sections,
            $"{department.Code}_{term.AcademicYear}_Bolum_Raporu",
            await InstitutionalSignersAsync(OrgRole.DepartmentHead, departmentId, "Bölüm Başkanı", ct)));
    }

    public async Task<ServiceResult<ReportDocument>> FacultyReportAsync(int termId, CancellationToken ct = default)
    {
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct);
        if (term is null)
        {
            return ServiceResult<ReportDocument>.Fail(ServiceErrorType.NotFound, "Dönem bulunamadı.");
        }

        var summaries = await SummariesAsync(db.CourseOfferings.AsNoTracking().Where(o => o.TermId == termId), ct);
        var rows = summaries
            .GroupBy(s => s.Offering.Course.Department.Name)
            .OrderBy(g => g.Key, StringComparer.Create(Tr, false))
            .Select(g =>
            {
                var results = g.Where(s => s.Average is not null).ToList();
                return (IReadOnlyList<string>)
                [
                    g.Key,
                    g.Count().ToString(Tr),
                    g.Count(s => s.PlanComplete).ToString(Tr),
                    results.Sum(s => s.Students ?? 0).ToString(Tr),
                    results.Count == 0 ? "—" : N(Math.Round(results.Average(s => s.Average!.Value), 2)),
                    results.Count == 0 ? "—" : N(Math.Round(results.Average(s => s.PassRate!.Value), 2))
                ];
            })
            .ToList();

        var header = new List<ReportField>
        {
            new("Akademik yıl", term.AcademicYear),
            new("Dönem", TermLabels.Season(term.Season)),
            new("Fakülte", "Teknoloji Fakültesi"),
            new("Rapor tarihi", DateTime.Now.ToString("dd.MM.yyyy HH:mm", Tr)),
        };
        var sections = new List<ReportSection>
        {
            new("Bölümler", Table: new ReportTable(
                ["Bölüm", "Açılan ders", "Tamamlanan", "Öğrenci", "Ortalama", "Geçme (%)"], rows)),
        };
        return ServiceResult<ReportDocument>.Ok(new ReportDocument("Fakülte Değerlendirme Raporu", header, sections,
            $"{term.AcademicYear}_Fakulte_Raporu",
            await InstitutionalSignersAsync(OrgRole.FacultyManagement, null, "Dekanlık", ct)));
    }

    public byte[] ToExcel(ReportDocument report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Rapor");
        var row = 1;
        sheet.Cell(row, 1).Value = report.Title;
        sheet.Cell(row++, 1).Style.Font.SetBold().Font.SetFontSize(14);
        foreach (var f in report.Header)
        {
            sheet.Cell(row, 1).Value = f.Label;
            sheet.Cell(row++, 2).Value = f.Value;
        }

        foreach (var section in report.Sections)
        {
            row++;
            sheet.Cell(row++, 1).Value = section.Heading;
            sheet.Cell(row - 1, 1).Style.Font.SetBold();
            foreach (var p in section.Paragraphs ?? [])
            {
                sheet.Cell(row++, 1).Value = p;
            }

            foreach (var f in section.Fields ?? [])
            {
                sheet.Cell(row, 1).Value = f.Label;
                sheet.Cell(row++, 2).Value = f.Value;
            }

            if (section.Table is { } table)
            {
                for (var c = 0; c < table.Columns.Count; c++)
                {
                    sheet.Cell(row, c + 1).Value = table.Columns[c];
                    sheet.Cell(row, c + 1).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F5C518"));
                }

                row++;
                foreach (var r in table.Rows)
                {
                    for (var c = 0; c < r.Count; c++)
                    {
                        sheet.Cell(row, c + 1).Value = r[c];
                    }

                    row++;
                }
            }
        }

        sheet.Columns().AdjustToContents(1, 60);
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }
}
