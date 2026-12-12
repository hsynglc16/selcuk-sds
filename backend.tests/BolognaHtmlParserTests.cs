using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

/// <summary>Parser tests against pages trimmed from bolognayeni.selcuk.edu.tr (see the comment at the top of each fixture).</summary>
public class BolognaHtmlParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Bologna", name));

    [Fact]
    public void Course_list_reads_code_name_semester_ects_type_coordinator_and_detail_hash()
    {
        var courses = BolognaHtmlParser.ParseCourseList(Fixture("bm-dersler-1-sinif.html"));

        Assert.Equal(16, courses.Count);
        Assert.Equal(16, courses.Select(c => c.Code).Distinct().Count());
        Assert.All(courses, c => Assert.Equal(CourseType.Compulsory, c.CourseType));
        Assert.Equal(8, courses.Count(c => c.Semester == 1));
        Assert.Equal(8, courses.Count(c => c.Semester == 2));

        var math = courses.Single(c => c.Code == "3301151");
        Assert.Equal(("MATEMATİK-1", (int?)1, (decimal?)6m, "SEMA SERVİ"), (math.Name, math.Semester, math.Ects, math.CoordinatorName));
        Assert.Equal("2e235e220f5be47684f2e8c6288a17a3df9245a85f58c97162be064930c4395c", math.BolognaCourseId);

        var discrete = courses.Single(c => c.Code == "3301258");
        Assert.Equal(("AYRIK MATEMATİK", (int?)2, (decimal?)6m, "ZÜLEYHA YILMAZ ACAR"),
            (discrete.Name, discrete.Semester, discrete.Ects, discrete.CoordinatorName));
        Assert.Equal("5f2b041164858368057cca136f4129213098d3a6d51ac9487d722cf44299855e", discrete.BolognaCourseId);
    }

    [Fact]
    public void Coordinator_names_have_no_title_on_the_new_site_and_parse_to_a_plain_name()
    {
        var courses = BolognaHtmlParser.ParseCourseList(Fixture("bm-dersler-1-sinif.html"));

        var esma = InstructorNames.Parse(courses.Single(c => c.Code == "3301152").CoordinatorName)!;
        Assert.Equal(("Esma Eryılmaz Doğan", (string?)null), (esma.FullName, esma.Title));
        Assert.All(courses, c => Assert.NotNull(InstructorNames.Parse(c.CoordinatorName)));
    }

    [Fact]
    public void Semester_follows_the_class_year_card_and_the_season_bar()
    {
        var html = FakeList(
            ("2. Sınıf", "Güz Dönemi", "3301351", "aa"),
            ("2. Sınıf", "Bahar Dönemi", "3301461", "bb"),
            ("4. Sınıf", "Bahar Dönemi", "3301851", "cc"),
            ("Seçmeli Havuz", "Güz Dönemi", "3301999", "dd"));

        var bySemester = BolognaHtmlParser.ParseCourseList(html).ToDictionary(c => c.Code, c => c.Semester);

        Assert.Equal(3, bySemester["3301351"]);
        Assert.Equal(4, bySemester["3301461"]);
        Assert.Equal(8, bySemester["3301851"]);
        Assert.Null(bySemester["3301999"]); // unknown year heading: semester unknown, not guessed
    }

    [Fact]
    public void Placeholder_row_of_an_empty_semester_is_skipped()
    {
        // Makine Mühendisliği, 4. Sınıf has a semester without courses.
        var html = FakeList(("4. Sınıf", "Güz Dönemi", "3303751", "aa"))
            .Replace("</tbody>", "</tbody>") +
            "<div class=\"p-3 bg-light border-bottom\"> Bahar Dönemi </div><table><thead><tr><th>Kod</th><th>Ders Adı</th><th>Koordinatör</th>" +
            "<th>AKTS</th><th>Tip</th><th>Dil</th></tr></thead><tbody><tr><td colspan=\"6\" class=\"text-center text-muted py-3\">Ders bulunamadı.</td></tr></tbody></table>";

        var course = Assert.Single(BolognaHtmlParser.ParseCourseList(html));
        Assert.Equal("3303751", course.Code);
    }

    [Fact]
    public void Elective_type_and_empty_coordinator_are_read()
    {
        var html = FakeList(("3. Sınıf", "Güz Dönemi", "3301561", "aa"))
            .Replace("Normal Ders (Zorunlu)", "Seçmeli Ders")
            .Replace("<td class=\"small text-dark\">X Y</td>", "<td class=\"small text-dark\"></td>");

        var course = Assert.Single(BolognaHtmlParser.ParseCourseList(html));
        Assert.Equal(CourseType.Elective, course.CourseType);
        Assert.Null(course.CoordinatorName);
    }

    [Fact]
    public void Course_detail_reads_hours_outcomes_and_coordinator_of_fizik_1()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(Fixture("bm-detail-3301152-fizik1.html"));

        Assert.Equal((3, 1), (detail.TheoryHours, detail.PracticeHours));
        Assert.Equal(10, detail.Outcomes.Count);
        Assert.Equal("Fiziksel büyüklüklerin SI birim sistemindeki temel birimlerini ve türetilmiş birimlerini tanımlar ve listeler.", detail.Outcomes[0]);
        Assert.Equal("Newton'un hareket kanunlarını açıklar ve günlük hayattaki fiziksel olaylarla ilişkilendirerek yorumlar.", detail.Outcomes[1]);
        Assert.StartsWith("Grup çalışmalarında ve proje ödevlerinde", detail.Outcomes[9]);

        var coordinator = Assert.Single(detail.Instructors);
        Assert.Equal(new BolognaInstructor("ESMA ERYILMAZ DOĞAN", BolognaInstructorRole.Coordinator), coordinator);
        Assert.Equal("ESMA ERYILMAZ DOĞAN", detail.CoordinatorName);
    }

    [Fact]
    public void English_translation_under_an_outcome_is_not_part_of_the_outcome()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(Fixture("bm-detail-3301252-fizik2-outcomes-en.html"));

        Assert.Equal((3, 1), (detail.TheoryHours, detail.PracticeHours));
        Assert.Equal(2, detail.Outcomes.Count);
        Assert.EndsWith("elektrostatik problemlerinin çözümünde kuramsal olarak kullanır.", detail.Outcomes[0]);
        Assert.All(detail.Outcomes, o => Assert.DoesNotContain("Uses", o));
        Assert.All(detail.Outcomes, o => Assert.DoesNotContain("Formulates", o));
    }

    [Fact]
    public void Instructors_list_coordinator_first_without_duplicates_or_empty_names()
    {
        // Seen on the site: a row with an empty type repeating the coordinator, a coordinator row with an empty name,
        // and courses whose only row is "Öğretim Elemanı".
        var html = FakeDetailWithStaff(
            ("Öğretim Elemanı", "ONUR İNAN"),
            ("Koordinatör", "ZİYA ÖZÇELİK"),
            ("", "ZİYA ÖZÇELİK"),
            ("Koordinatör", ""),
            ("Öğretim Elemanı", "Onur İnan"),
            ("Öğretim Elemanı", "TAHİR SAĞ"));

        var detail = BolognaHtmlParser.ParseCourseDetail(html);

        Assert.Equal(
            new[]
            {
                new BolognaInstructor("ZİYA ÖZÇELİK", BolognaInstructorRole.Coordinator),
                new BolognaInstructor("ONUR İNAN", BolognaInstructorRole.Instructor),
                new BolognaInstructor("TAHİR SAĞ", BolognaInstructorRole.Instructor)
            },
            detail.Instructors);
        Assert.Equal("ZİYA ÖZÇELİK", detail.CoordinatorName);

        var onlyInstructor = BolognaHtmlParser.ParseCourseDetail(FakeDetailWithStaff(("Öğretim Elemanı", "ADİLCAN ERUYGUR")));
        Assert.Null(onlyInstructor.CoordinatorName);
        Assert.Single(onlyInstructor.Instructors);
    }

    [Fact]
    public void Detail_without_outcome_table_returns_no_outcomes()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail("<html><body><table><tr><td>Ders Adı</td></tr></table></body></html>");
        Assert.Empty(detail.Outcomes);
        Assert.Empty(detail.Instructors);
        Assert.Null(detail.TheoryHours);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Bakım çalışması</body></html>")]
    [InlineData("<table><tr><td>12")]
    [InlineData("<table><thead><tr><th>Kod</th></tr></thead><tbody><tr><td>3301151</td></tr></tbody></table>")]
    public void Garbage_list_returns_empty(string html) =>
        Assert.Empty(BolognaHtmlParser.ParseCourseList(html));

    [Theory]
    [InlineData("")]
    [InlineData("<div>Ders Öğrenim Çıktıları</div><table><tr><td>1")]
    public void Broken_detail_returns_empty_without_throwing(string html)
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(html);
        Assert.Empty(detail.Outcomes);
        Assert.Null(detail.TheoryHours);
        Assert.Null(detail.PracticeHours);
    }

    [Fact]
    public void Detail_with_only_the_program_matrix_returns_no_outcomes()
    {
        var html = "<div class=\"bg-light border\">Ders Öğrenim Çıktıları ve Program Çıktıları İlişkisi</div>" +
                   "<table><thead><tr><th></th><th>DÖÇ 1</th></tr></thead><tbody><tr><td>1</td><td>Something</td></tr></tbody></table>";
        Assert.Empty(BolognaHtmlParser.ParseCourseDetail(html).Outcomes);
    }

    [Fact]
    public void Detail_without_hours_label_returns_null_hours()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail("<html><body><table><tr><td> 4 / 0 </td></tr></table></body></html>");
        Assert.Null(detail.TheoryHours);
        Assert.Null(detail.PracticeHours);
    }

    [Theory]
    [InlineData("teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans", "teknoloji_fakultesi-bilgisayar_muhendisligi")]
    [InlineData("teknoloji-elektrik_elektronik_muhendisligi-elektrik_elektronik_muhendisligi-lisans", "teknoloji_fakultesi-elektrikelektronik_muhendisligi")]
    [InlineData("teknoloji_fakultesi-makine_muhendisligi", "teknoloji_fakultesi-makine_muhendisligi")]
    [InlineData("fen_fakultesi-matematik", "fen_fakultesi-matematik")]
    public void Old_program_ids_map_to_the_new_site(string id, string expected)
    {
        Assert.Equal(expected, BolognaPrograms.Normalize(id));
        Assert.Equal($"https://bolognayeni.selcuk.edu.tr/{expected}/dersler", BolognaPrograms.CourseListUrl("https://bolognayeni.selcuk.edu.tr/", id));
    }

    /// <summary>Course-plan page with one course per (year heading, season bar).</summary>
    private static string FakeList(params (string year, string season, string code, string hash)[] rows) =>
        string.Concat(rows.Select(r =>
            $"<div class=\"card-header bg-primary\"><i class=\"fas fa-layer-group\"></i> {r.year} </div>" +
            $"<div class=\"p-3 bg-light border-bottom\"><i class=\"fas fa-leaf\"></i> {r.season} </div>" +
            "<table><thead><tr><th>Kod</th><th>Ders Adı</th><th>Koordinatör</th><th>AKTS</th><th>Tip</th><th>Dil</th></tr></thead><tbody>" +
            $"<tr><td class=\"ps-3 course-code\">{r.code}</td><td><a class=\"course-detail-trigger\" data-hash=\"{r.hash}\"> DERS {r.code} </a></td>" +
            "<td class=\"small text-dark\">X Y</td><td>4</td><td><span class=\"badge\">Normal Ders (Zorunlu)</span></td><td>TÜRKÇE</td></tr>" +
            "</tbody></table>"));

    private static string FakeDetailWithStaff(params (string type, string name)[] staff) =>
        "<div class=\"bg-light border p-2\">DERS ÖĞRETİM ÜYELERİ</div><table><thead><tr><th>Öğretim Üye Tipi</th><th>Adı Soyadı</th></tr></thead><tbody>" +
        string.Concat(staff.Select(s => $"<tr><td> {s.type} </td><td class=\"text-uppercase\"> {s.name} </td></tr>")) +
        "</tbody></table>";
}
