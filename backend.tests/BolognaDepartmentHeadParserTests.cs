using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class BolognaDepartmentHeadParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Bologna", name));

    [Fact]
    public void Live_about_page_does_not_publish_the_head()
    {
        Assert.Null(BolognaDepartmentHeadParser.Parse(Fixture("bm-hakkinda.html")));
    }

    [Fact]
    public void Reads_name_title_and_email_after_the_label()
    {
        var head = BolognaDepartmentHeadParser.Parse(
            "<div><strong>Bölüm Başkanı:</strong> Prof. Dr. Ayşe ÇELİK</div><p>E-posta: <a href=\"mailto:x\">Ayse.Celik@selcuk.edu.tr</a></p>" +
            "<footer>bilgi@selcuk.edu.tr</footer>");

        Assert.Equal(new BolognaDepartmentHead("Ayşe ÇELİK", "Prof. Dr.", "ayse.celik@selcuk.edu.tr"), head);
    }

    [Fact]
    public void Reads_name_from_the_next_line_and_skips_the_deputy()
    {
        var head = BolognaDepartmentHeadParser.Parse(
            "<dt>Bölüm Başkanı Yardımcısı</dt><dd>Dr. Öğr. Üyesi Ali VELİ</dd>" +
            "<dt>BÖLÜM BAŞKANI</dt><dd>Doç. Dr. Mehmet Can YILMAZ</dd>");

        Assert.Equal(new BolognaDepartmentHead("Mehmet Can YILMAZ", "Doç. Dr.", null), head);
    }

    [Fact]
    public void Department_headship_office_text_is_not_a_head()
    {
        Assert.Null(BolognaDepartmentHeadParser.Parse("<p>Bölüm Başkanlığı ile iletişime geçiniz.</p>"));
    }
}
