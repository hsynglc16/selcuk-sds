using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Reports;

public interface ICourseReportService
{
    Task<ServiceResult<CourseReportDto>> GetAsync(int offeringId, int? examId, CancellationToken ct = default);
    Task<ServiceResult<CourseReportDto>> UpdateAsync(int offeringId, int? examId, UpdateCourseReportRequest request, CancellationToken ct = default);
    Task<ServiceResult<CourseReportDto>> GenerateAiDraftAsync(int examId, CancellationToken ct = default);
    Task<ServiceResult<CourseReportDto>> SubmitAsync(int offeringId, int? examId, SubmitCourseReportRequest request, CancellationToken ct = default);
    Task<ServiceResult<CourseReportDto>> RequestRevisionAsync(int offeringId, int? examId, RequestRevisionRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<CourseReportDto>> ListForOfferingAsync(int offeringId, CancellationToken ct = default);
    Task<IReadOnlyList<SubmittedReportListItemDto>> ListSubmittedAsync(int? termId, CancellationToken ct = default);
    Task<CourseReport?> FindAsync(int offeringId, int? examId, CancellationToken ct = default);
}

/// <summary>
/// Hoca geri bildirimi madde 10 ve 11: sınavın genel değerlendirmesi (yapay zekâ taslağı + öğretim elemanının düzenlemesi)
/// ve raporun Taslak → Gönderildi → Revizyon istendi akışı. Bölüm başkanlığı yalnızca gönderilmiş raporları görür.
/// </summary>
public sealed class CourseReportService(
    AppDbContext db,
    ICurrentUser currentUser,
    IAccessScopeService access,
    IAuditLogger audit,
    IAiExamDataSource aiData,
    IAiGateway aiGateway) : ICourseReportService
{
    public const string NotEditable = "REPORT_NOT_EDITABLE";

    public async Task<CourseReport?> FindAsync(int offeringId, int? examId, CancellationToken ct = default) =>
        await db.CourseReports.AsNoTracking().FirstOrDefaultAsync(r => r.OfferingId == offeringId && r.ExamId == examId, ct);

    private async Task<CourseReport> GetOrCreateAsync(int offeringId, int? examId, CancellationToken ct)
    {
        var report = await db.CourseReports.FirstOrDefaultAsync(r => r.OfferingId == offeringId && r.ExamId == examId, ct);
        if (report is not null)
        {
            return report;
        }

        report = new CourseReport { OfferingId = offeringId, ExamId = examId };
        db.CourseReports.Add(report);
        await db.SaveChangesAsync(ct);
        return report;
    }

    private async Task<ServiceResult<(CourseOffering Offering, Exam? Exam)>> LoadAsync(int offeringId, int? examId, CancellationToken ct)
    {
        var offering = await db.CourseOfferings.AsNoTracking().Include(o => o.Course)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return ServiceResult<(CourseOffering, Exam?)>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        Exam? exam = null;
        if (examId is int id)
        {
            exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.OfferingId == offeringId, ct);
            if (exam is null)
            {
                return ServiceResult<(CourseOffering, Exam?)>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
            }
        }

        return ServiceResult<(CourseOffering, Exam?)>.Ok((offering, exam));
    }

    public async Task<ServiceResult<CourseReportDto>> GetAsync(int offeringId, int? examId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(offeringId, examId, ct);
        if (!loaded.IsSuccess)
        {
            return ServiceResult<CourseReportDto>.Fail(loaded.ErrorType!.Value, loaded.Error!);
        }

        var report = await GetOrCreateAsync(offeringId, examId, ct);
        return ServiceResult<CourseReportDto>.Ok(await ToDtoAsync(report, loaded.Value.Offering, loaded.Value.Exam, ct));
    }

    public async Task<IReadOnlyList<CourseReportDto>> ListForOfferingAsync(int offeringId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(offeringId, null, ct);
        if (!loaded.IsSuccess)
        {
            return [];
        }

        var exams = await db.Exams.AsNoTracking().Where(e => e.OfferingId == offeringId).OrderBy(e => e.ExamType).ToListAsync(ct);
        var reports = await db.CourseReports.AsNoTracking().Where(r => r.OfferingId == offeringId).ToListAsync(ct);
        var result = new List<CourseReportDto>();
        foreach (var exam in exams)
        {
            var r = reports.FirstOrDefault(x => x.ExamId == exam.Id) ?? new CourseReport { OfferingId = offeringId, ExamId = exam.Id };
            result.Add(await ToDtoAsync(r, loaded.Value.Offering, exam, ct));
        }

        var term = reports.FirstOrDefault(x => x.ExamId == null) ?? new CourseReport { OfferingId = offeringId };
        result.Add(await ToDtoAsync(term, loaded.Value.Offering, null, ct));
        return result;
    }

    public async Task<ServiceResult<CourseReportDto>> UpdateAsync(
        int offeringId, int? examId, UpdateCourseReportRequest request, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(offeringId, examId, ct);
        if (!loaded.IsSuccess)
        {
            return ServiceResult<CourseReportDto>.Fail(loaded.ErrorType!.Value, loaded.Error!);
        }

        var report = await GetOrCreateAsync(offeringId, examId, ct);
        if (report.Status == ReportStatus.Submitted)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Conflict,
                "Rapor Bölüm Başkanlığına gönderildi; değiştirmek için bölüm başkanının revizyon istemesi gerekir.", NotEditable);
        }

        var old = new { report.GeneralEvaluation, report.HighSampleCount, report.MiddleSampleCount, report.LowSampleCount };
        report.GeneralEvaluation = string.IsNullOrWhiteSpace(request.GeneralEvaluation) ? null : request.GeneralEvaluation.Trim();
        report.HighSampleCount = request.HighSampleCount;
        report.MiddleSampleCount = request.MiddleSampleCount;
        report.LowSampleCount = request.LowSampleCount;
        report.EvaluationUpdatedAt = DateTime.UtcNow;
        report.EvaluationUpdatedById = currentUser.UserId;

        audit.Record(examId is null ? AuditActions.TermEvaluationSaved : AuditActions.ExamEvaluationSaved, "CourseReport", report.Id,
            new { evaluationLength = old.GeneralEvaluation?.Length ?? 0, old.HighSampleCount, old.MiddleSampleCount, old.LowSampleCount },
            new { evaluationLength = report.GeneralEvaluation?.Length ?? 0, report.HighSampleCount, report.MiddleSampleCount, report.LowSampleCount, examId },
            departmentId: loaded.Value.Offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);
        return ServiceResult<CourseReportDto>.Ok(await ToDtoAsync(report, loaded.Value.Offering, loaded.Value.Exam, ct));
    }

    public async Task<ServiceResult<CourseReportDto>> GenerateAiDraftAsync(int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        // Gönderilmiş raporda yapay zekâ hiç çağrılmaz (gereksiz çağrı, bekleme ve kayıt oluşmaması için).
        var report = await GetOrCreateAsync(exam.OfferingId, examId, ct);
        if (report.Status == ReportStatus.Submitted)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Conflict, "Gönderilmiş raporda yeni taslak üretilemez.", NotEditable);
        }

        var aggregates = await aiData.GetAggregatesAsync(examId, ct);
        if (!aggregates.IsSuccess)
        {
            return ServiceResult<CourseReportDto>.Fail(aggregates.ErrorType!.Value, aggregates.Error!, aggregates.Code);
        }

        var a = aggregates.Value!;
        var response = await aiGateway.GenerateAsync(
            new AiCallInfo(AiFeatures.GeneralEvaluation, examId,
                "Sınavın tamamına ilişkin genel değerlendirme metni taslağı (öğretim elemanı düzenler).",
                $"Kimliksizleştirilmiş toplu veriler: {a.Participants} katılımcı, {a.Questions.Count} soru, {a.Outcomes.Count} çıktı; ad/numara gönderilmez."),
            new GeminiRequest(BuildPrompt(a), Schema), ct);
        var output = AiJson.Deserialize<ModelOutput>(response.Json);
        var text = Compose(output);
        if (string.IsNullOrWhiteSpace(text))
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Validation, "Yapay zekâ boş bir değerlendirme döndürdü; tekrar deneyin veya kendiniz yazın.");
        }

        report.AiDraftEvaluation = text;
        report.AiModel = response.ModelVersion is null || response.ModelVersion == response.Model
            ? response.Model
            : $"{response.Model} ({response.ModelVersion})";
        report.AiGeneratedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(exam.OfferingId, examId, ct);
    }

    public async Task<ServiceResult<CourseReportDto>> SubmitAsync(
        int offeringId, int? examId, SubmitCourseReportRequest request, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(offeringId, examId, ct);
        if (!loaded.IsSuccess)
        {
            return ServiceResult<CourseReportDto>.Fail(loaded.ErrorType!.Value, loaded.Error!);
        }

        var (offering, exam) = loaded.Value;
        if (exam is not null && !exam.IsCompleted)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Validation,
                "Sınav değerlendirmesi tamamlanmadan rapor gönderilemez (sınav sihirbazının son adımını tamamlayın).");
        }

        if (exam is null && !await db.Exams.AnyAsync(e => e.OfferingId == offeringId && e.IsCompleted, ct))
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Validation, "Tamamlanmış sınav olmadan dönem sonu raporu gönderilemez.");
        }

        var report = await GetOrCreateAsync(offeringId, examId, ct);
        if (report.Status == ReportStatus.Submitted)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Conflict, "Rapor zaten gönderildi.", NotEditable);
        }

        if (exam is not null && string.IsNullOrWhiteSpace(report.GeneralEvaluation))
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Validation,
                "Göndermeden önce sınavın genel değerlendirmesini yazın veya yapay zekâ taslağını düzenleyip kaydedin.");
        }

        var oldStatus = report.Status;
        report.Status = ReportStatus.Submitted;
        report.SubmittedAt = DateTime.UtcNow;
        report.SubmittedById = currentUser.UserId;
        report.SubmissionNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        audit.Record(examId is null ? AuditActions.TermReportSubmitted : AuditActions.ExamReportSubmitted, "CourseReport", report.Id,
            new { status = oldStatus.ToString() }, new { status = report.Status.ToString(), examId, report.SubmissionNote },
            departmentId: offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);
        return ServiceResult<CourseReportDto>.Ok(await ToDtoAsync(report, offering, exam, ct));
    }

    public async Task<ServiceResult<CourseReportDto>> RequestRevisionAsync(
        int offeringId, int? examId, RequestRevisionRequest request, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(offeringId, examId, ct);
        if (!loaded.IsSuccess)
        {
            return ServiceResult<CourseReportDto>.Fail(loaded.ErrorType!.Value, loaded.Error!);
        }

        if (string.IsNullOrWhiteSpace(request.Note))
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Validation, "Revizyon gerekçesi zorunludur.");
        }

        var report = await GetOrCreateAsync(offeringId, examId, ct);
        if (report.Status != ReportStatus.Submitted)
        {
            return ServiceResult<CourseReportDto>.Fail(ServiceErrorType.Conflict, "Yalnızca gönderilmiş bir rapor için revizyon istenebilir.");
        }

        report.Status = ReportStatus.RevisionRequested;
        report.ReviewedAt = DateTime.UtcNow;
        report.ReviewedById = currentUser.UserId;
        report.ReviewNote = request.Note.Trim();
        audit.Record(examId is null ? AuditActions.TermReportRevisionRequested : AuditActions.ExamReportRevisionRequested, "CourseReport", report.Id,
            new { status = ReportStatus.Submitted.ToString() }, new { status = report.Status.ToString(), examId },
            report.ReviewNote, loaded.Value.Offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);
        return ServiceResult<CourseReportDto>.Ok(await ToDtoAsync(report, loaded.Value.Offering, loaded.Value.Exam, ct));
    }

    public async Task<IReadOnlyList<SubmittedReportListItemDto>> ListSubmittedAsync(int? termId, CancellationToken ct = default)
    {
        var profile = await access.GetProfileAsync(ct);
        if (!profile.IsFacultyManagement && profile.HeadOfDepartmentIds.Count == 0)
        {
            return [];
        }

        var heads = profile.HeadOfDepartmentIds.ToList();
        var query = db.CourseReports.AsNoTracking()
            .Include(r => r.Offering).ThenInclude(o => o.Course).ThenInclude(c => c.Department)
            .Include(r => r.Offering).ThenInclude(o => o.Term)
            .Include(r => r.Offering).ThenInclude(o => o.Staff).ThenInclude(s => s.User)
            .Include(r => r.Exam)
            .Where(r => r.Status != ReportStatus.Draft);
        if (!profile.IsFacultyManagement)
        {
            query = query.Where(r => heads.Contains(r.Offering.Course.DepartmentId));
        }

        if (termId is int t)
        {
            query = query.Where(r => r.Offering.TermId == t);
        }

        var rows = await query.OrderByDescending(r => r.SubmittedAt).ToListAsync(ct);
        return rows.Select(r => new SubmittedReportListItemDto(
            r.Id, r.OfferingId, r.ExamId, r.Offering.Course.CourseCode, r.Offering.Course.CourseName,
            r.Offering.Course.Department.Name, r.Offering.Term.AcademicYear, TermLabels.Season(r.Offering.Term.Season),
            TitleOf(r.Exam), string.Join(", ", r.Offering.Staff.Select(s => s.User.FullName)),
            r.Status, r.SubmittedAt, r.ReviewedAt, r.ReviewNote)).ToList();
    }

    public static string TitleOf(Exam? exam) => exam is null
        ? "Dönem sonu raporu"
        : exam.ExamType switch
        {
            ExamType.Midterm => "Ara sınav (Vize) raporu",
            ExamType.Final => "Final sınavı raporu",
            ExamType.Makeup => "Bütünleme sınavı raporu",
            _ => "Sınav raporu"
        };

    private async Task<CourseReportDto> ToDtoAsync(CourseReport r, CourseOffering offering, Exam? exam, CancellationToken ct)
    {
        var profile = await access.GetProfileAsync(ct);
        var target = new AccessTarget(offering.Course.DepartmentId, offering.Id, null);
        var isStaff = profile.OfferingRoles.ContainsKey(offering.Id);
        var canReview = AccessRules.IsAllowed(profile, Permission.ReviewReports, target);
        var ids = new[] { r.SubmittedById, r.ReviewedById }.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        string? Name(int? id) => id is int v && names.TryGetValue(v, out var n) ? n : null;

        // Reviewers who are not staff of the course never see a draft's content.
        var hideContent = !isStaff && r.Status != ReportStatus.Submitted;
        return new CourseReportDto(
            r.Id, r.OfferingId, r.ExamId, TitleOf(exam), r.Status,
            hideContent ? null : r.GeneralEvaluation,
            isStaff ? r.AiDraftEvaluation : null,
            isStaff ? r.AiModel : null,
            isStaff ? r.AiGeneratedAt : null,
            hideContent ? null : r.EvaluationUpdatedAt,
            r.HighSampleCount, r.MiddleSampleCount, r.LowSampleCount,
            r.SubmittedAt, Name(r.SubmittedById), r.SubmissionNote,
            r.ReviewedAt, Name(r.ReviewedById), r.ReviewNote,
            exam?.IsCompleted ?? true,
            isStaff && r.Status != ReportStatus.Submitted,
            canReview && r.Status == ReportStatus.Submitted,
            r.Status != ReportStatus.Submitted && AccessRules.IsAllowed(profile, Permission.SubmitReport, target));
    }

    private static string BuildPrompt(AiExamAggregates a)
    {
        var data = new
        {
            sinif = new { katilimci = a.Participants, maksimumPuan = a.MaxScore, ortalama = a.AverageScore, medyan = a.MedianScore, standartSapma = a.StandardDeviation, basariOrani = a.ClassSuccessRate },
            sorular = a.Questions.Select(q => new { soru = q.Number, basariOrani = q.SuccessRate, bosOrani = q.EmptyRate, enCokSecilenYanlisSik = q.MostChosenWrongOption }),
            ciktilar = a.Outcomes.Select(o => new { kod = o.Code, aciklama = o.Description, sorular = o.QuestionNumbers, basariOrani = o.SuccessRate })
        };

        return $"""
            Bir üniversite sınavının toplu (kimliksizleştirilmiş) başarı verileri aşağıdadır. Öğretim elemanının düzenleyeceği,
            sınavın TAMAMINI kapsayan bir genel değerlendirme taslağı yaz. Bölümler:
            - genelBasari: sınıfın genel başarı durumu (ortalama, medyan, başarı oranı ve dağılımın yorumu).
            - zorlanilanKonular: öğrencilerin zorlandığı sorular/konular (düşük başarılı sorular ve ilgili çıktılar).
            - basariliCiktilar: başarıyla kazanılan öğrenme çıktıları.
            - eksikKazanimlar: eksik kalan kazanımlar (düşük başarılı veya ölçülmemiş çıktılar).
            - iyilestirmeOnerileri: öğretim sürecine yönelik somut iyileştirme önerileri.
            Kurallar: Türkçe, resmî ve kısa paragraflar (her bölüm 2–5 cümle). Yalnızca verideki sayıları kullan, sayı uydurma.
            Oranlar 0–100 arası yüzdedir. Notların değiştirilmesini önerme; karar öğretim elemanınındır.
            Veri:
            {AiJson.Serialize(data)}
            """;
    }

    private static readonly JsonObject Schema = AiJson.Obj(new JsonObject
    {
        ["genelBasari"] = AiJson.Str(),
        ["zorlanilanKonular"] = AiJson.Str(),
        ["basariliCiktilar"] = AiJson.Str(),
        ["eksikKazanimlar"] = AiJson.Str(),
        ["iyilestirmeOnerileri"] = AiJson.Str()
    }, "genelBasari", "zorlanilanKonular", "basariliCiktilar", "eksikKazanimlar", "iyilestirmeOnerileri");

    internal static string Compose(ModelOutput? o)
    {
        if (o is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        void Add(string heading, string? body)
        {
            if (string.IsNullOrWhiteSpace(body)) return;
            if (sb.Length > 0) sb.AppendLine();
            sb.AppendLine(heading);
            sb.AppendLine(body.Trim());
        }

        Add("1. Genel başarı durumu", o.GenelBasari);
        Add("2. Öğrencilerin zorlandığı konular", o.ZorlanilanKonular);
        Add("3. Başarılı olunan öğrenme çıktıları", o.BasariliCiktilar);
        Add("4. Eksik kalan kazanımlar", o.EksikKazanimlar);
        Add("5. Öğretim sürecine yönelik iyileştirme önerileri", o.IyilestirmeOnerileri);
        return sb.ToString().Trim();
    }

    internal sealed class ModelOutput
    {
        public string? GenelBasari { get; set; }
        public string? ZorlanilanKonular { get; set; }
        public string? BasariliCiktilar { get; set; }
        public string? EksikKazanimlar { get; set; }
        public string? IyilestirmeOnerileri { get; set; }
    }
}
