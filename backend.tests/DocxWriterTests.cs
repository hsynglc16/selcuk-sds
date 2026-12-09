using System.IO.Compression;
using System.Xml.Linq;
using SelcukSDS.Api.Services.Reports;

namespace SelcukSDS.Tests;

public class DocxWriterTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static XDocument DocumentXml(ReportDocument report)
    {
        using var zip = new ZipArchive(new MemoryStream(DocxWriter.Write(report)));
        using var stream = zip.GetEntry("word/document.xml")!.Open();
        return XDocument.Load(stream);
    }

    [Fact]
    public void Tables_have_a_grid_and_every_row_matches_it()
    {
        var report = new ReportDocument("Rapor", [new ReportField("Bölüm", "BM")],
        [
            new ReportSection("Dersler", Table: new ReportTable(["Ders", "Ortalama", "Durum"],
                [["FİZİK-1", "55,78", "Tamamlandı"], ["MATEMATİK-1"]]))
        ], "rapor");

        var tbl = Assert.Single(DocumentXml(report).Descendants(W + "tbl"));

        Assert.Equal(3, tbl.Element(W + "tblGrid")!.Elements(W + "gridCol").Count());
        Assert.All(tbl.Elements(W + "tr"), tr => Assert.Equal(3, tr.Elements(W + "tc").Count()));
        Assert.Null(tbl.Descendants(W + "tblStyle").FirstOrDefault());
    }

    [Fact]
    public void Control_characters_are_removed_so_the_xml_stays_valid()
    {
        var report = new ReportDocument("Başlık\u0001 & <test>", [], [new ReportSection("Bölüm\u000B")], "rapor");

        var texts = DocumentXml(report).Descendants(W + "t").Select(t => t.Value).ToList();

        Assert.Contains("Başlık & <test>", texts);
        Assert.Contains("Bölüm", texts);
    }
}
