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

        if (report.Signers is { Count: > 0 } signers)
        {
            body.Append(Paragraph(string.Empty));
            body.Append(SignatureTable(signers));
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

    /// <summary>Usable width of a landscape A4 page with 0.5" margins, in twentieths of a point.</summary>
    private const int TableWidthTwips = 16838 - 2 * 720;

    private static string Table(ReportTable table)
    {
        var columns = table.Columns.Count;
        if (columns == 0) return string.Empty;
        var cellWidth = TableWidthTwips / columns;

        var sb = new StringBuilder();
        // Word requires w:tblGrid; the table style is omitted because the package has no styles part.
        sb.Append($"""<w:tbl><w:tblPr><w:tblW w:w="{cellWidth * columns}" w:type="dxa"/><w:tblBorders>""");
        foreach (var side in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
        {
            sb.Append($"""<w:{side} w:val="single" w:sz="4" w:space="0" w:color="999999"/>""");
        }

        sb.Append("""</w:tblBorders><w:tblLayout w:type="fixed"/></w:tblPr><w:tblGrid>""");
        for (var c = 0; c < columns; c++)
        {
            sb.Append($"""<w:gridCol w:w="{cellWidth}"/>""");
        }

        sb.Append("</w:tblGrid>");
        sb.Append(Row(table.Columns, columns, cellWidth, header: true));
        foreach (var row in table.Rows)
        {
            sb.Append(Row(row, columns, cellWidth, header: false));
        }

        sb.Append("</w:tbl>");
        return sb.ToString();
    }

    public const string DateLine = "Tarih: ....../....../..........";
    public const string SignatureLine = "İmza: ..............................";

    /// <summary>Borderless signature block, one column per signer (at most three per row); kept on one page.</summary>
    private static string SignatureTable(IReadOnlyList<ReportSigner> signers)
    {
        const int perRow = 3;
        var columns = Math.Min(perRow, signers.Count);
        var cellWidth = TableWidthTwips / columns;
        var sb = new StringBuilder($"""<w:tbl><w:tblPr><w:tblW w:w="{cellWidth * columns}" w:type="dxa"/><w:tblLayout w:type="fixed"/></w:tblPr><w:tblGrid>""");
        for (var c = 0; c < columns; c++)
        {
            sb.Append($"""<w:gridCol w:w="{cellWidth}"/>""");
        }

        sb.Append("</w:tblGrid>");
        foreach (var chunk in signers.Chunk(perRow))
        {
            sb.Append("""<w:tr><w:trPr><w:cantSplit/></w:trPr>""");
            for (var c = 0; c < columns; c++)
            {
                sb.Append($"""<w:tc><w:tcPr><w:tcW w:w="{cellWidth}" w:type="dxa"/></w:tcPr>""");
                if (c < chunk.Length)
                {
                    var s = chunk[c];
                    sb.Append(KeepParagraph(s.Role, bold: true, size: 18));
                    sb.Append(KeepParagraph(SignerName(s), bold: false, size: 20));
                    sb.Append(KeepParagraph(DateLine, bold: false, size: 20));
                    sb.Append(KeepParagraph(SignatureLine, bold: false, size: 20));
                }
                else
                {
                    sb.Append("<w:p/>");
                }

                sb.Append("</w:tc>");
            }

            sb.Append("</w:tr>");
        }

        sb.Append("</w:tbl>");
        return sb.ToString();
    }

    /// <summary>"Unvan Ad Soyad", or a dotted line to fill in by hand when the post has no holder.</summary>
    public static string SignerName(ReportSigner s) =>
        string.IsNullOrWhiteSpace(s.FullName)
            ? "Unvan, Ad Soyad: ..............................."
            : string.IsNullOrWhiteSpace(s.Title) ? s.FullName : $"{s.Title} {s.FullName}";

    private static string KeepParagraph(string text, bool bold, int size) =>
        $"""<w:p><w:pPr><w:keepNext/><w:keepLines/><w:spacing w:before="120"/></w:pPr>{Run(text, bold, size)}</w:p>""";

    /// <summary>Exactly <paramref name="columns"/> cells per row: a row must match the table grid.</summary>
    private static string Row(IReadOnlyList<string> cells, int columns, int cellWidth, bool header)
    {
        var sb = new StringBuilder("<w:tr>");
        for (var c = 0; c < columns; c++)
        {
            var cell = c < cells.Count ? cells[c] : string.Empty;
            var shading = header ? """<w:shd w:val="clear" w:color="auto" w:fill="F5C518"/>""" : string.Empty;
            sb.Append($"""<w:tc><w:tcPr><w:tcW w:w="{cellWidth}" w:type="dxa"/>{shading}</w:tcPr><w:p>{Run(cell, header, 18)}</w:p></w:tc>""");
        }

        sb.Append("</w:tr>");
        return sb.ToString();
    }

    /// <summary>XML-escapes and drops characters XML 1.0 forbids (control characters would make Word reject the file).</summary>
    internal static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var clean = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch is '\t' or '\n' or '\r' || ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF) clean.Append(ch);
        }

        return SecurityElement.Escape(clean.ToString()) ?? string.Empty;
    }
}
