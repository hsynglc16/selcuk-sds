using System.IO.Compression;
using System.Security;
using System.Text;

namespace SelcukSDS.Api.Services.Reports;

/// <summary>Minimal WordprocessingML (.docx) writer built on System.IO.Compression — no third-party library.</summary>
public static class DocxWriter
{
    public static byte[] Write(ReportDocument report)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """);
            Add(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            Add(zip, "word/document.xml", DocumentXml(report));
        }

        return ms.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content.Trim());
    }

    private static string DocumentXml(ReportDocument report)
    {
        var body = new StringBuilder();
        body.Append(Paragraph(report.Title, bold: true, size: 32));
        foreach (var f in report.Header)
        {
            body.Append(Paragraph($"{f.Label}: {f.Value}", size: 20));
        }

        foreach (var section in report.Sections)
        {
            body.Append(Paragraph(string.Empty));
            body.Append(Paragraph(section.Heading, bold: true, size: 26));
            foreach (var p in section.Paragraphs ?? [])
            {
                body.Append(Paragraph(p));
            }

            foreach (var f in section.Fields ?? [])
            {
                body.Append(Paragraph($"{f.Label}: {f.Value}"));
            }

            if (section.Table is { } table)
            {
                body.Append(Table(table));
            }
        }

        body.Append("""<w:sectPr><w:pgSz w:w="16838" w:h="11906" w:orient="landscape"/><w:pgMar w:top="720" w:right="720" w:bottom="720" w:left="720" w:header="0" w:footer="0" w:gutter="0"/></w:sectPr>""");
        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{body}</w:body></w:document>
            """;
    }

    private static string Run(string text, bool bold, int size) =>
        $"""<w:r><w:rPr><w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:cs="Calibri"/>{(bold ? "<w:b/>" : "")}<w:sz w:val="{size}"/></w:rPr><w:t xml:space="preserve">{Escape(text)}</w:t></w:r>""";

    private static string Paragraph(string text, bool bold = false, int size = 22) =>
        $"<w:p>{Run(text, bold, size)}</w:p>";

    private static string Table(ReportTable table)
    {
        var sb = new StringBuilder();
        sb.Append("""<w:tbl><w:tblPr><w:tblStyle w:val="TableGrid"/><w:tblW w:w="0" w:type="auto"/><w:tblBorders>""");
        foreach (var side in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
        {
            sb.Append($"""<w:{side} w:val="single" w:sz="4" w:space="0" w:color="999999"/>""");
        }

        sb.Append("</w:tblBorders></w:tblPr>");
        sb.Append(Row(table.Columns, header: true));
        foreach (var row in table.Rows)
        {
            sb.Append(Row(row, header: false));
        }

        sb.Append("</w:tbl>");
        return sb.ToString();
    }

    private static string Row(IReadOnlyList<string> cells, bool header)
    {
        var sb = new StringBuilder("<w:tr>");
        foreach (var cell in cells)
        {
            var shading = header ? """<w:shd w:val="clear" w:color="auto" w:fill="F5C518"/>""" : string.Empty;
            sb.Append($"<w:tc><w:tcPr>{shading}</w:tcPr><w:p>{Run(cell, header, 18)}</w:p></w:tc>");
        }

        sb.Append("</w:tr>");
        return sb.ToString();
    }

    private static string Escape(string text) => SecurityElement.Escape(text) ?? string.Empty;
}
