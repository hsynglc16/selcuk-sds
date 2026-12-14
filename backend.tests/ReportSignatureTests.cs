using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Assessment;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Reports;
using SelcukSDS.Tests.TestSupport;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>Every report ends with a hand-signature block naming its signer (unvan, ad soyad); date and signature stay blank.</summary>
public class ReportSignatureTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static ReportService Reports(OrgFixture f)
    {
        var user = new FakeCurrentUser(f.ResponsibleId);
        var plans = new AssessmentPlanService(f.Db, user, new AuditLogger(f.Db, user));
        var scoring = new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance);
        return new ReportService(f.Db, scoring, new TermEvaluationService(f.Db, plans));
    }

    private static async Task SetTitleAsync(OrgFixture f, int userId, string title)
    {
        var u = await f.Db.Users.SingleAsync(x => x.Id == userId);
        u.Title = title;
        await f.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Course_reports_are_signed_by_the_responsible_instructor_with_title()
    {
        var f = await OrgFixture.CreateAsync();
        await SetTitleAsync(f, f.ResponsibleId, "Dr. Öğr. Üyesi");
        var responsible = await f.Db.Users.SingleAsync(u => u.Id == f.ResponsibleId);
        var reports = Reports(f);

        var exam = await reports.ExamReportAsync(f.ActiveExamId);
        Assert.True(exam.IsSuccess, exam.Error);
        var term = await reports.TermReportAsync(f.ActiveOfferingId);
        Assert.True(term.IsSuccess, term.Error);

        foreach (var report in new[] { exam.Value!, term.Value! })
        {
            var signer = Assert.Single(report.Signers!);
            Assert.Equal(ReportService.ResponsibleSignerRole, signer.Role);
            Assert.Equal("Dr. Öğr. Üyesi", signer.Title);
            Assert.Equal(responsible.FullName, signer.FullName); // the assistant does not sign
        }
    }

    [Fact]
    public async Task Course_report_without_a_responsible_gets_a_blank_signature_line()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.OfferingStaff.RemoveRange(f.Db.OfferingStaff.Where(s => s.OfferingId == f.ActiveOfferingId && s.Role == StaffRole.Responsible));
        await f.Db.SaveChangesAsync();

        var term = await Reports(f).TermReportAsync(f.ActiveOfferingId);

        var signer = Assert.Single(term.Value!.Signers!);
        Assert.Equal(string.Empty, signer.FullName);
        Assert.Equal(ReportService.ResponsibleSignerRole, signer.Role);
    }

    [Fact]
    public async Task Department_report_is_signed_by_the_current_head_and_faculty_report_by_dekanlik()
    {
        var f = await OrgFixture.CreateAsync();
        await SetTitleAsync(f, f.HeadBmId, "Prof. Dr.");
        var head = await f.Db.Users.SingleAsync(u => u.Id == f.HeadBmId);
        var dean = await f.Db.Users.SingleAsync(u => u.Id == f.DeanId);
        var reports = Reports(f);

        var department = await reports.DepartmentReportAsync(f.BmId, f.ActiveTermId);
        var headSigner = Assert.Single(department.Value!.Signers!);
        Assert.Equal(("Bölüm Başkanı", "Prof. Dr.", head.FullName), (headSigner.Role, headSigner.Title, headSigner.FullName));

        var faculty = await reports.FacultyReportAsync(f.ActiveTermId);
        var deanSigner = Assert.Single(faculty.Value!.Signers!);
        Assert.Equal(("Dekanlık", dean.FullName), (deanSigner.Role, deanSigner.FullName));

        // A revoked head no longer signs; the line is left blank for the new holder.
        var assignment = await f.Db.UserRoleAssignments.SingleAsync(r => r.UserId == f.HeadBmId && r.Role == OrgRole.DepartmentHead);
        assignment.RevokedAt = DateTime.UtcNow;
        await f.Db.SaveChangesAsync();
        var vacant = await reports.DepartmentReportAsync(f.BmId, f.ActiveTermId);
        Assert.Equal(string.Empty, Assert.Single(vacant.Value!.Signers!).FullName);
    }

    [Fact]
    public void Word_report_ends_with_name_date_and_signature_lines()
    {
        var report = new ReportDocument("Rapor", [], [new ReportSection("Özet", Paragraphs: ["Metin"])], "rapor",
            [new ReportSigner(ReportService.ResponsibleSignerRole, "Doç. Dr.", "Ayşe Yılmaz"), new ReportSigner("Bölüm Başkanı", null, "")]);

        using var zip = new ZipArchive(new MemoryStream(DocxWriter.Write(report)));
        using var stream = zip.GetEntry("word/document.xml")!.Open();
        var doc = XDocument.Load(stream);
        var tbl = doc.Descendants(W + "tbl").Last();
        var texts = tbl.Descendants(W + "t").Select(t => t.Value).ToList();

        Assert.Contains("Doç. Dr. Ayşe Yılmaz", texts);
        Assert.Contains(DocxWriter.SignerName(new ReportSigner("Bölüm Başkanı", null, "")), texts);
        Assert.Equal(2, texts.Count(t => t == DocxWriter.DateLine));
        Assert.Equal(2, texts.Count(t => t == DocxWriter.SignatureLine));
        Assert.Equal(2, tbl.Element(W + "tblGrid")!.Elements(W + "gridCol").Count());
        // The block is the last thing in the body (before the section properties).
        Assert.Equal(W + "tbl", doc.Root!.Element(W + "body")!.Elements().Reverse().Skip(1).First().Name);
    }

    [Fact]
    public void Report_without_signers_renders_no_signature_table()
    {
        var report = new ReportDocument("Rapor", [], [new ReportSection("Özet", Paragraphs: ["Metin"])], "rapor");
        using var zip = new ZipArchive(new MemoryStream(DocxWriter.Write(report)));
        using var stream = zip.GetEntry("word/document.xml")!.Open();
        Assert.Empty(XDocument.Load(stream).Descendants(W + "tbl"));
    }
}

/// <summary>Data behind the optical form of the student report: per-booklet answer key and classic questions flagged.</summary>
public class StudentOpticalDataTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ScoringService _scoring;

    public StudentOpticalDataTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-optical-{Guid.NewGuid()}").Options);
        _scoring = new ScoringService(_db, new FileParsingService(), NullLogger<ScoringService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private static string Optical(string no, string name, char booklet, string answers) =>
        $"{no.PadRight(9)[..9]}V{name.PadRight(30)[..30]}{booklet}{answers}";

    private static MemoryStream ClassList(params (string No, string Name, decimal? Q3)[] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Liste");
        ws.Cell(1, 1).Value = "Öğrenci No";
        ws.Cell(1, 2).Value = "Ad Soyad";
        ws.Cell(1, 3).Value = "Soru 3";
        for (var i = 0; i < rows.Length; i++)
        {
            ws.Cell(i + 2, 1).Value = rows[i].No;
            ws.Cell(i + 2, 2).Value = rows[i].Name;
            if (rows[i].Q3 is { } q) ws.Cell(i + 2, 3).Value = q;
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private async Task<Exam> ExamAsync(EvaluationType type, int booklets)
    {
        await DbSeeder.SeedAsync(_db, new BCryptPasswordHasher(workFactor: 4), NullLogger.Instance,
            new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var exam = new Exam
        {
            OfferingId = (await _db.CourseOfferings.FirstAsync()).Id,
            ExamType = ExamType.Midterm,
            EvaluationType = type,
            MaxScore = 100m,
            QuestionCount = 3,
            BookletCount = booklets,
            DistributePointsDynamically = true,
            CurrentStep = 1
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        return exam;
    }

    private static BookletAnswerKeyInput Booklet(string type, string keys, bool lastOpen = false) => new()
    {
        BookletType = type,
        Questions = keys.Select((k, i) => new ExamQuestionInput
        {
            QuestionNumber = i + 1,
            CorrectOptions = lastOpen && i == keys.Length - 1 ? null : k.ToString(),
            IsOpenEnded = lastOpen && i == keys.Length - 1
        }).ToList()
    };

    [Fact]
    public async Task Booklet_B_student_is_checked_against_the_B_key_in_their_own_numbering()
    {
        var exam = await ExamAsync(EvaluationType.MultipleChoice, booklets: 2);
        using var list = ClassList(("202100001", "Ayşe Örnek", null), ("202100002", "Mehmet Deneme", null));
        using var optical = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n",
            Optical("202100001", "AYSE ORNEK", 'A', "ABD"), Optical("202100002", "MEHMET DENEME", 'B', "C E"))));
        Assert.True((await _scoring.UploadFilesAsync(exam.Id, list, optical)).IsSuccess);
        var key = await _scoring.SaveAnswerKeyAsync(exam.Id, new SaveAnswerKeyRequest
        {
            MaxScore = 100m, QuestionCount = 3, BookletCount = 2, DistributePointsDynamically = true,
            Booklets = [Booklet("A", "ABC"), Booklet("B", "CAB")]
        });
        Assert.True(key.IsSuccess, key.Error);
        var saved = await _db.Exams.SingleAsync(e => e.Id == exam.Id);
        saved.BookletMappingConfirmedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var calc = await _scoring.CalculateScoresAsync(exam.Id);
        Assert.True(calc.IsSuccess, calc.Error);

        var analysis = (await _scoring.GetExamAnalysisAsync(exam.Id)).Value!;
        var b = analysis.Students.Single(s => s.StudentNumber == "202100002");
        Assert.Equal("B", b.BookletType);
        Assert.Equal(["C", "A", "B"], b.Answers.Select(a => a.CorrectOptions));
        Assert.Equal(("C", true), (b.Answers[0].GivenAnswer, b.Answers[0].IsCorrect));
        Assert.True(b.Answers[1].IsEmpty);
        Assert.Equal(("E", false), (b.Answers[2].GivenAnswer, b.Answers[2].IsCorrect));
        Assert.All(b.Answers, a => Assert.False(a.IsOpenEnded));

        var a = analysis.Students.Single(s => s.StudentNumber == "202100001");
        Assert.Equal(["A", "B", "C"], a.Answers.Select(x => x.CorrectOptions));

        // Exam report score list: anonymous by default, number and name when asked for.
        var user = new FakeCurrentUser(1);
        var reports = new ReportService(_db, _scoring,
            new TermEvaluationService(_db, new AssessmentPlanService(_db, user, new AuditLogger(_db, user))));
        var anonymous = (await reports.ExamReportAsync(exam.Id)).Value!;
        var anonList = anonymous.Sections.Single(s => s.Heading == ReportService.AnonymousScoresHeading).Table!;
        Assert.Equal(["Öğrenci", "Puan"], anonList.Columns);
        Assert.Equal(["Öğrenci 1", "Öğrenci 2"], anonList.Rows.Select(r => r[0]));
        Assert.DoesNotContain(anonymous.Sections, s => s.Heading == ReportService.IdentifiedScoresHeading);
        Assert.EndsWith("_Sinav_Raporu", anonymous.FileBaseName);

        var identified = (await reports.ExamReportAsync(exam.Id, showStudentIdentities: true)).Value!;
        var named = identified.Sections.Single(s => s.Heading == ReportService.IdentifiedScoresHeading).Table!;
        Assert.Equal(["Sıra", "Öğrenci No", "Ad Soyad", "Puan"], named.Columns);
        Assert.Equal(["202100001", "202100002"], named.Rows.Select(r => r[1]).Order());
        Assert.Contains(named.Rows, r => r[1] == "202100001" && r[2] == "Ayşe Örnek");
        Assert.DoesNotContain(identified.Sections, s => s.Heading == ReportService.AnonymousScoresHeading);
        Assert.EndsWith("_Sinav_Raporu_Kimlikli", identified.FileBaseName);
    }

    [Fact]
    public async Task Classic_questions_of_a_mixed_exam_are_flagged_open_ended()
    {
        var exam = await ExamAsync(EvaluationType.Mixed, booklets: 1);
        using var list = ClassList(("202100001", "Ayşe Örnek", 30m));
        using var optical = new MemoryStream(Encoding.UTF8.GetBytes(Optical("202100001", "AYSE ORNEK", 'A', "AC")));
        Assert.True((await _scoring.UploadFilesAsync(exam.Id, list, optical)).IsSuccess);
        var key = await _scoring.SaveAnswerKeyAsync(exam.Id, new SaveAnswerKeyRequest
        {
            MaxScore = 100m, QuestionCount = 3, BookletCount = 1, DistributePointsDynamically = true,
            Booklets = [Booklet("A", "ABX", lastOpen: true)]
        });
        Assert.True(key.IsSuccess, key.Error);
        Assert.True((await _scoring.CalculateScoresAsync(exam.Id)).IsSuccess);

        var student = (await _scoring.GetExamAnalysisAsync(exam.Id)).Value!.Students.Single();
        Assert.Equal([false, false, true], student.Answers.Select(x => x.IsOpenEnded));
        Assert.False(student.Answers[1].IsCorrect);
    }
}
