using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

/// <param name="QuestionScores">Open-ended per-question points read from "Soru 1".."Soru N" columns; null when the list has none.</param>
public sealed record ParsedClassStudent(
    string StudentNumber, string FullName, decimal? InitialScore = null, IReadOnlyDictionary<int, decimal>? QuestionScores = null);

public sealed record ParsedProjectScore(string StudentNumber, decimal ProjectScore);

public sealed record ParsedOpticalLine(
    string RawLine,
    string ParsedStudentNumber,
    string ParsedExamType,
    string ParsedName,
    string BookletType,
    string RawAnswers);

public interface IFileParsingService
{
    IReadOnlyList<ParsedClassStudent> ParseClassListExcel(Stream excelStream);
    IReadOnlyList<ParsedProjectScore> ParseProjectScoresExcel(Stream excelStream);
    IReadOnlyList<ParsedOpticalLine> ParseOpticalFile(Stream txtStream, OpticalFormSetting settings);
    string DecodeTurkishText(ReadOnlySpan<byte> bytes);
}

public sealed partial class FileParsingService : IFileParsingService
{
    static FileParsingService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public IReadOnlyList<ParsedClassStudent> ParseClassListExcel(Stream excelStream)
    {
        using var workbook = new XLWorkbook(excelStream);
        var worksheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException("Excel dosyasında çalışma sayfası bulunamadı.");

        var usedRange = worksheet.RangeUsed();
        if (usedRange is null)
        {
            return [];
        }

        var rows = usedRange.RowsUsed().ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        int studentNoCol = 1;
        int fullNameCol = 2;
        int? lastNameCol = null;
        int? scoreCol = null;
        var questionCols = new SortedDictionary<int, int>();
        int startRowIndex = 0;

        // İlk satırları tarayarak başlık satırını tespit et
        for (int r = 0; r < Math.Min(5, rows.Count); r++)
        {
            var row = rows[r];
            int? detectedNoCol = null;
            int? detectedNameCol = null;
            int? detectedSurnameCol = null;
            int? detectedScoreCol = null;
            var detectedQuestionCols = new SortedDictionary<int, int>();

            foreach (var cell in row.CellsUsed())
            {
                var header = NormalizeHeader(cell.GetString());
                var colNumber = cell.Address.ColumnNumber;

                if (TryQuestionHeader(header, out var questionNumber))
                {
                    detectedQuestionCols.TryAdd(questionNumber, colNumber);
                }
                else if (detectedNoCol is null && IsStudentNumberHeader(header))
                {
                    detectedNoCol = colNumber;
                }
                else if (detectedNameCol is null && IsFullNameHeader(header))
                {
                    detectedNameCol = colNumber;
                }
                else if (detectedNameCol is null && (header is "AD" or "ADI" or "ISIM" or "FIRSTNAME"))
                {
                    detectedNameCol = colNumber;
                }
                else if (detectedSurnameCol is null && (header is "SOYAD" or "SOYADI" or "SOYISIM" or "LASTNAME"))
                {
                    detectedSurnameCol = colNumber;
                }
                else if (detectedScoreCol is null && IsScoreHeader(header))
                {
                    detectedScoreCol = colNumber;
                }
            }

            if (detectedNoCol.HasValue && detectedNameCol.HasValue)
            {
                studentNoCol = detectedNoCol.Value;
                fullNameCol = detectedNameCol.Value;
                lastNameCol = detectedSurnameCol;
                scoreCol = detectedScoreCol;
                questionCols = detectedQuestionCols;
                startRowIndex = r + 1;
                break;
            }
        }

        // Başlık satırı eşleşmediyse ama ilk satır metin içeriyorsa yine de başlık olarak atla
        if (startRowIndex == 0 && rows.Count > 1)
        {
            var firstCellText = CleanCellString(rows[0].Cell(studentNoCol));
            if (!string.IsNullOrEmpty(firstCellText) && !firstCellText.Any(char.IsDigit))
            {
                startRowIndex = 1;
            }
        }

        var results = new List<ParsedClassStudent>();
        var seenStudentNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = startRowIndex; i < rows.Count; i++)
        {
            var row = rows[i];
            var studentNo = CleanStudentNumber(row.Cell(studentNoCol));
            var fullName = CleanCellString(row.Cell(fullNameCol));

            if (lastNameCol.HasValue)
            {
                var surname = CleanCellString(row.Cell(lastNameCol.Value));
                if (!string.IsNullOrWhiteSpace(surname))
                {
                    fullName = $"{fullName} {surname}".Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(studentNo) || string.IsNullOrWhiteSpace(fullName))
            {
                continue;
            }

            // Başlık tekrarı olan satırları atla
            if (IsStudentNumberHeader(NormalizeHeader(studentNo)))
            {
                continue;
            }

            Dictionary<int, decimal>? questionScores = null;
            if (questionCols.Count > 0)
            {
                questionScores = [];
                foreach (var (questionNumber, col) in questionCols)
                {
                    // An empty cell counts as 0 points; the student still sat the exam.
                    questionScores[questionNumber] = TryReadDecimal(row.Cell(col), out var points) ? Math.Max(0m, points) : 0m;
                }
            }

            decimal? initialScore = null;
            if (scoreCol.HasValue && TryReadDecimal(row.Cell(scoreCol.Value), out var parsedScore))
            {
                initialScore = parsedScore;
            }
            else if (questionScores is not null)
            {
                // No total column: the total is the sum of the question points.
                initialScore = questionScores.Values.Sum();
            }
            else if (scoreCol is null)
            {
                int fallbackScoreCol = lastNameCol.HasValue
                    ? Math.Max(studentNoCol, Math.Max(fullNameCol, lastNameCol.Value)) + 1
                    : Math.Max(studentNoCol, fullNameCol) + 1;

                if (fallbackScoreCol <= 10 && TryReadDecimal(row.Cell(fallbackScoreCol), out var fallbackScore))
                {
                    initialScore = fallbackScore;
                }
            }

            // -1 in the total column marks an absent student: no per-question points are kept.
            if (initialScore is < 0m)
            {
                questionScores = null;
            }

            if (seenStudentNumbers.Add(studentNo))
            {
                results.Add(new ParsedClassStudent(studentNo, CollapseWhitespace(fullName), initialScore, questionScores));
            }
        }

        return results;
    }

    public IReadOnlyList<ParsedProjectScore> ParseProjectScoresExcel(Stream excelStream)
    {
        using var workbook = new XLWorkbook(excelStream);
        var worksheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException("Excel dosyasında çalışma sayfası bulunamadı.");

        var usedRange = worksheet.RangeUsed();
        if (usedRange is null)
        {
            return [];
        }

        var rows = usedRange.RowsUsed().ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        int studentNoCol = 1;
        int scoreCol = 2;
        int startRowIndex = 0;

        for (int r = 0; r < Math.Min(5, rows.Count); r++)
        {
            var row = rows[r];
            int? detectedNoCol = null;
            int? detectedScoreCol = null;

            foreach (var cell in row.CellsUsed())
            {
                var header = NormalizeHeader(cell.GetString());
                var colNumber = cell.Address.ColumnNumber;

                if (detectedNoCol is null && IsStudentNumberHeader(header))
                {
                    detectedNoCol = colNumber;
                }
                else if (detectedScoreCol is null && IsScoreHeader(header))
                {
                    detectedScoreCol = colNumber;
                }
            }

            if (detectedNoCol.HasValue && detectedScoreCol.HasValue)
            {
                studentNoCol = detectedNoCol.Value;
                scoreCol = detectedScoreCol.Value;
                startRowIndex = r + 1;
                break;
            }
        }

        if (startRowIndex == 0 && rows.Count > 1)
        {
            var firstNo = CleanCellString(rows[0].Cell(studentNoCol));
            if (!string.IsNullOrEmpty(firstNo) && !firstNo.Any(char.IsDigit))
            {
                startRowIndex = 1;
                // Eğer 3 sütun varsa (Öğrenci No | Ad Soyad | Proje Notu) 3. sütunu dene
                if (rows[1].CellsUsed().Count() >= 3 && !TryReadDecimal(rows[1].Cell(2), out _) && TryReadDecimal(rows[1].Cell(3), out _))
                {
                    scoreCol = 3;
                }
            }
            else if (rows[0].CellsUsed().Count() >= 3 && !TryReadDecimal(rows[0].Cell(2), out _) && TryReadDecimal(rows[0].Cell(3), out _))
            {
                scoreCol = 3;
            }
        }

        var results = new List<ParsedProjectScore>();
        var byStudent = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        for (int i = startRowIndex; i < rows.Count; i++)
        {
            var row = rows[i];
            var studentNo = CleanStudentNumber(row.Cell(studentNoCol));
            if (string.IsNullOrWhiteSpace(studentNo) || IsStudentNumberHeader(NormalizeHeader(studentNo)))
            {
                continue;
            }

            if (TryReadDecimal(row.Cell(scoreCol), out var score))
            {
                byStudent[studentNo] = score;
            }
        }

        foreach (var (studentNo, score) in byStudent)
        {
            results.Add(new ParsedProjectScore(studentNo, score));
        }

        return results;
    }

    public IReadOnlyList<ParsedOpticalLine> ParseOpticalFile(Stream txtStream, OpticalFormSetting settings)
    {
        using var ms = new MemoryStream();
        txtStream.CopyTo(ms);
        var content = DecodeTurkishText(ms.GetBuffer().AsSpan(0, (int)ms.Length));

        var results = new List<ParsedOpticalLine>();
        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var studentNo = SafeSubstringOneBased(line, settings.StudentNoStart, settings.StudentNoEnd).Trim();
            var examType = SafeSubstringOneBased(line, settings.ExamTypeCol, settings.ExamTypeCol).Trim();
            var parsedName = CollapseWhitespace(SafeSubstringOneBased(line, settings.FullNameStart, settings.FullNameEnd));
            var booklet = SafeSubstringOneBased(line, settings.BookletCol, settings.BookletCol).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(booklet))
            {
                booklet = "A";
            }

            var rawAnswers = settings.QuestionCount > 0
                ? SafeSubstringOneBased(line, settings.AnswersStart, settings.AnswersEnd).TrimEnd('\r', '\n')
                : (line.Length >= settings.AnswersStart && settings.AnswersStart >= 1
                    ? line[(settings.AnswersStart - 1)..].TrimEnd('\r', '\n')
                    : string.Empty);

            results.Add(new ParsedOpticalLine(
                RawLine: line,
                ParsedStudentNumber: studentNo,
                ParsedExamType: examType,
                ParsedName: parsedName,
                BookletType: booklet,
                RawAnswers: rawAnswers));
        }

        return results;
    }

    /// <summary>
    /// UTF-8 (BOM'lu veya BOM'suz) bayt dizisini çözer; geçersiz UTF-8 dizisi varsa
    /// Türkçe karakterlerin bozulmaması için Windows-1254 (CodePage 1254) kodlamasına geçer.
    /// </summary>
    public string DecodeTurkishText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        // UTF-8 BOM
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes[3..]);
        }

        // UTF-16 LE / BE BOM
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            var windows1254 = Encoding.GetEncoding(1254);
            return windows1254.GetString(bytes);
        }
    }

    /// <summary>1 tabanlı ve bitiş dahil Substring(startIndex - 1, endIndex - startIndex + 1) güvenli kesimi.</summary>
    public static string SafeSubstringOneBased(string line, int startIndex, int endIndex)
    {
        if (string.IsNullOrEmpty(line) || startIndex < 1 || endIndex < startIndex)
        {
            return string.Empty;
        }

        var zeroStart = startIndex - 1;
        if (zeroStart >= line.Length)
        {
            return string.Empty;
        }

        var length = Math.Min(endIndex - startIndex + 1, line.Length - zeroStart);
        return line.Substring(zeroStart, length);
    }

    /// <summary>0 tabanlı ve bitiş dahil Substring(start, end - start + 1) güvenli kesimi.</summary>
    public static string SafeSubstringInclusive(string line, int start, int end)
    {
        if (string.IsNullOrEmpty(line) || start < 0 || end < start || start >= line.Length)
        {
            return string.Empty;
        }

        var length = Math.Min(end - start + 1, line.Length - start);
        return line.Substring(start, length);
    }

    private static string CleanStudentNumber(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return string.Empty;
        }

        if (cell.DataType == XLDataType.Number)
        {
            return ((long)Math.Round(cell.GetDouble())).ToString(CultureInfo.InvariantCulture);
        }

        var raw = cell.GetFormattedString().Trim();
        if (raw.EndsWith(".0", StringComparison.Ordinal) || raw.EndsWith(",0", StringComparison.Ordinal))
        {
            raw = raw[..^2];
        }

        return raw.Trim();
    }

    private static string CleanCellString(IXLCell cell) =>
        cell.IsEmpty() ? string.Empty : cell.GetFormattedString().Trim();

    private static bool TryReadDecimal(IXLCell cell, out decimal value)
    {
        value = 0m;
        if (cell.IsEmpty())
        {
            return false;
        }

        if (cell.DataType == XLDataType.Number)
        {
            value = (decimal)cell.GetDouble();
            return true;
        }

        var raw = cell.GetFormattedString().Trim().Replace(',', '.');
        return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
    }

    private static string CollapseWhitespace(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        return string.Join(' ', input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string NormalizeHeader(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Trim())
        {
            var mapped = ch switch
            {
                'ı' or 'I' or 'İ' or 'i' => 'I',
                'ğ' or 'Ğ' => 'G',
                'ü' or 'Ü' => 'U',
                'ş' or 'Ş' => 'S',
                'ö' or 'Ö' => 'O',
                'ç' or 'Ç' => 'C',
                _ when char.IsLetterOrDigit(ch) => char.ToUpperInvariant(ch),
                _ => '\0'
            };

            if (mapped != '\0')
            {
                sb.Append(mapped);
            }
        }

        return sb.ToString();
    }

    private static bool IsStudentNumberHeader(string normalized) =>
        normalized is "OGRENCINO" or "OGRENCINUMARASI" or "OGRNO" or "NUMARA" or "NO" or "STUDENTNO" or "STUDENTNUMBER" or "STUDENTID";

    private static bool IsFullNameHeader(string normalized) =>
        normalized is "ADSOYAD" or "ADISOYADI" or "ISIMSOYISIM" or "ADSOYADI" or "OGRENCIADI" or "OGRENCIADSOYAD" or "FULLNAME" or "NAME";

    private static bool IsScoreHeader(string normalized) =>
        normalized is "PROJE" or "PROJENOTU" or "PROJEPUANI" or "PUAN" or "PUANI" or "PUANLAR" or "NOT" or "NOTU" or "NOTLAR"
            or "SINAVPUANI" or "SINAVNOTU" or "KLASIK" or "KLASIKPUAN" or "KLASIKNOTU" or "ACIKUCLU" or "HAMPUAN"
            or "VIZE" or "VIZENOTU" or "VIZEPUANI" or "FINAL" or "FINALNOTU" or "FINALPUANI"
            or "BUTUNLEME" or "BUTUNLEMENOTU" or "BUTUNLEMEPUANI"
            or "PROJECT" or "PROJECTSCORE" or "SCORE"
            or "TOPLAM" or "TOPLAMPUAN" or "TOPLAMPUANI" or "TOPLAMNOT" or "TOTAL";

    [GeneratedRegex(@"^(?:SORU|S|Q)(?<n>\d{1,3})(?:PUAN|PUANI)?$|^(?<n>\d{1,3})SORU$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex QuestionHeaderRx();

    /// <summary>"Soru 1", "S1", "Q1", "1. Soru" (after <see cref="NormalizeHeader"/>) → 1.</summary>
    internal static bool TryQuestionHeader(string normalized, out int questionNumber)
    {
        questionNumber = 0;
        var match = QuestionHeaderRx().Match(normalized);
        return match.Success
               && int.TryParse(match.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out questionNumber)
               && questionNumber is >= 1 and <= 200;
    }
}
