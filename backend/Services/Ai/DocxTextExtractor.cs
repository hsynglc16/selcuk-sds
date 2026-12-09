using System.IO.Compression;
using System.Text;
using System.Xml;

namespace SelcukSDS.Api.Services.Ai;

/// <summary>
/// Extracts readable text from a .docx (word/document.xml) without extra libraries.
/// Paragraph breaks and table cells are kept; images become "[görsel]", equations keep their text as "[denklem: ...]".
/// </summary>
public static class DocxTextExtractor
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const long MaxDocumentXmlBytes = 50L * 1024 * 1024;

    public static string Extract(Stream docx)
    {
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(docx, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("Word dosyası açılamadı (geçerli bir .docx değil).", ex);
        }

        using (zip)
        {
            var entry = zip.GetEntry("word/document.xml")
                ?? throw new InvalidDataException("Word dosyasında belge içeriği (word/document.xml) bulunamadı.");
            if (entry.Length > MaxDocumentXmlBytes)
            {
                throw new InvalidDataException("Word dosyasının içeriği çok büyük.");
            }

            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreWhitespace = false
            });
            return Walk(reader);
        }
    }

    private static string Walk(XmlReader reader)
    {
        var text = new StringBuilder();
        var mathDepth = 0;
        var inRow = false;
        var cellStarted = false;
        var inText = false;

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    var isEmpty = reader.IsEmptyElement;
                    var ns = reader.NamespaceURI;
                    var name = reader.LocalName;

                    if (ns == M && name == "oMath" && !isEmpty)
                    {
                        mathDepth++;
                        text.Append(" [denklem: ");
                    }
                    else if (name == "t" && !isEmpty && ((ns == W && mathDepth == 0) || (ns == M && mathDepth > 0)))
                    {
                        inText = true;
                    }
                    else if (name is "drawing" or "pict" or "imagedata" or "object")
                    {
                        if (name != "imagedata") text.Append(" [görsel] ");
                    }
                    else if (ns == W)
                    {
                        switch (name)
                        {
                            case "tab":
                                text.Append('\t');
                                break;
                            case "br":
                            case "cr":
                                text.Append('\n');
                                break;
                            case "tr":
                                inRow = true;
                                cellStarted = false;
                                break;
                            case "tc":
                                if (cellStarted)
                                {
                                    // The previous cell's paragraph end left a space; keep one separator.
                                    while (text.Length > 0 && text[^1] == ' ') text.Length--;
                                    text.Append(" | ");
                                }

                                cellStarted = true;
                                break;
                        }
                    }
                    break;
                }
                case XmlNodeType.Text:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.Whitespace:
                case XmlNodeType.CDATA:
                    if (inText) text.Append(reader.Value);
                    break;
                case XmlNodeType.EndElement:
                {
                    var ns = reader.NamespaceURI;
                    var name = reader.LocalName;
                    if (name == "t")
                    {
                        inText = false;
                    }
                    else if (ns == M && name == "oMath" && mathDepth > 0)
                    {
                        mathDepth--;
                        text.Append("] ");
                    }
                    else if (ns == W && name == "p")
                    {
                        // Paragraphs inside a table row stay on the row's line.
                        text.Append(inRow ? ' ' : '\n');
                    }
                    else if (ns == W && name == "tr")
                    {
                        inRow = false;
                        cellStarted = false;
                        text.Append('\n');
                    }
                    else if (ns == W && name == "tbl")
                    {
                        text.Append('\n');
                    }
                    break;
                }
            }
        }

        return Normalize(text.ToString());
    }

    private static string Normalize(string value)
    {
        var lines = value.Replace("\r", string.Empty).Split('\n').Select(l => l.TrimEnd());
        var result = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                if (++blank > 1) continue;
            }
            else
            {
                blank = 0;
            }
            result.Append(line).Append('\n');
        }
        return result.ToString().Trim();
    }
}
