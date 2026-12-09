using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class BolognaHtmlParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Bologna", name));

    [Fact]
    public void Course_list_reads_all_118_bm_courses_with_semester_ects_and_type()
    {
        var courses = BolognaHtmlParser.ParseCourseList(Fixture("bm-course-list.html"));

        Assert.Equal(118, courses.Count);
        Assert.Equal(118, courses.Select(c => c.Code).Distinct().Count());
        Assert.Equal(44, courses.Count(c => c.CourseType == CourseType.Compulsory));
        Assert.Equal(74, courses.Count(c => c.CourseType == CourseType.Elective));

        var math = courses.Single(c => c.Code == "3301151");
        Assert.Equal("MATEMATİK-1", math.Name);
        Assert.Equal(1, math.Semester);
        Assert.Equal(6m, math.Ects);
        Assert.Equal("38467", math.BolognaCourseId);
        Assert.All(courses, c => Assert.InRange(c.Semester ?? 0, 1, 8));
    }

    [Fact]
    public void Course_list_reads_the_coordinator_and_every_title_is_stripped()
    {
        var courses = BolognaHtmlParser.ParseCourseList(Fixture("bm-course-list.html"));

        var math = courses.Single(c => c.Code == "3301151");
        Assert.Equal("DR. ÖĞRETİM ÜYESİ SEMA SERVİ", math.CoordinatorName);
        var sema = InstructorNames.Parse(math.CoordinatorName)!;
        Assert.Equal("Sema Servi", sema.FullName);
        Assert.Equal("Dr. Öğretim Üyesi", sema.Title);

        Assert.All(courses, c =>
        {
            var parsed = InstructorNames.Parse(c.CoordinatorName);
            Assert.NotNull(parsed);
            Assert.DoesNotContain(".", parsed!.FullName);
            Assert.DoesNotMatch(@"^(Dr|Prof|Doç|Öğr|Arş)", parsed.FullName);
        });
    }

    [Fact]
    public void Course_detail_reads_hours_and_the_six_outcomes_of_matematik_1()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(Fixture("bm-detail-38467-matematik1.html"));

        Assert.Equal(4, detail.TheoryHours);
        Assert.Equal(0, detail.PracticeHours);
        Assert.Equal(6, detail.Outcomes.Count);
        Assert.Equal("Temel sayı kümelerini ve çeşitlerini, denklem ve eşitsizlikleri tanımlayabilme", detail.Outcomes[0]);
        Assert.Equal("Türev uygulamaları ile grafik çizimi yapabilme", detail.Outcomes[5]);
    }

    [Fact]
    public void Detail_without_outcome_table_returns_no_outcomes()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail("<html><body><table><tr><td>Ders Adı</td></tr></table></body></html>");
        Assert.Empty(detail.Outcomes);
        Assert.Null(detail.TheoryHours);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Bakım çalışması</body></html>")]
    [InlineData("<table><tr><td><b>12")]
    public void Garbage_list_returns_empty(string html) =>
        Assert.Empty(BolognaHtmlParser.ParseCourseList(html));

    [Theory]
    [InlineData("")]
    [InlineData("<table><tr><td>D.Ö.Ç.1")]
    public void Broken_detail_returns_empty_without_throwing(string html)
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(html);
        Assert.Empty(detail.Outcomes);
        Assert.Null(detail.TheoryHours);
        Assert.Null(detail.PracticeHours);
    }

    [Fact]
    public void Detail_with_only_program_matrix_header_returns_no_outcomes()
    {
        var html = "<table><thead><tr><td>DERS ÖĞRENİM ÇIKTILARI VE PROGRAM ÇIKTILARI İLİŞKİLERİ</td></tr></thead>" +
                   "<tbody><tr><td>D.Ö.Ç.1</td><td>Something</td></tr></tbody></table>";
        Assert.Empty(BolognaHtmlParser.ParseCourseDetail(html).Outcomes);
    }

    [Fact]
    public void Detail_without_hours_label_returns_null_hours()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail("<html><body><span>4 / 0</span></body></html>");
        Assert.Null(detail.TheoryHours);
        Assert.Null(detail.PracticeHours);
    }
}
