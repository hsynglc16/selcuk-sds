using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Ai;

public interface IAiAnswerKeyService
{
    /// <summary>Parses a question file into a DRAFT answer key. Nothing is saved; the instructor confirms in the key step.</summary>
    Task<ServiceResult<ParseQuestionFileResponse>> ParseQuestionFileAsync(
        int examId, string fileName, Stream content, long length, CancellationToken ct);
}

public sealed class AiAnswerKeyService(AppDbContext db, IAiGateway gateway) : IAiAnswerKeyService
{
    public const long MaxFileBytes = 15L * 1024 * 1024;
    private const int MaxDocxChars = 200_000;
    private static readonly string[] OptionLetters = ["A", "B", "C", "D", "E"];

    public async Task<ServiceResult<ParseQuestionFileResponse>> ParseQuestionFileAsync(
        int examId, string fileName, Stream content, long length, CancellationToken ct)
    {
        if (length <= 0)
        {
            return Invalid("Dosya boş.");
        }

        if (length > MaxFileBytes)
        {
            return Invalid("Soru dosyası en fazla 15 MB olabilir.");
        }

        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<ParseQuestionFileResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var kind = DetectKind(fileName, bytes);

        GeminiRequest request;
        string inputSummary;
        switch (kind)
        {
            case FileKind.Pdf:
                request = new GeminiRequest(BuildPrompt(exam, null), Schema, bytes, "application/pdf");
                inputSummary = $"PDF soru dosyası ({bytes.Length / 1024} KB); öğrenci verisi içermez.";
                break;
            case FileKind.Docx:
                string text;
                try
                {
                    text = DocxTextExtractor.Extract(new MemoryStream(bytes));
                }
                catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
                {
                    return Invalid(ex is InvalidDataException ? ex.Message : "Word dosyası okunamadı.");
                }

                if (string.IsNullOrWhiteSpace(text))
                {
                    return Invalid("Word dosyasında okunabilir metin bulunamadı.");
                }

                if (text.Length > MaxDocxChars) text = text[..MaxDocxChars];
                request = new GeminiRequest(BuildPrompt(exam, text), Schema);
                inputSummary = $"Word soru dosyasından çıkarılan metin ({text.Length} karakter); öğrenci verisi içermez.";
                break;
            case FileKind.LegacyDoc:
                return Invalid("Eski .doc biçimi desteklenmiyor; dosyayı .docx veya PDF olarak kaydedip yükleyin.");
            default:
                return Invalid("Yalnızca PDF veya Word (.docx) soru dosyası yüklenebilir.");
        }

        var response = await gateway.GenerateAsync(
            new AiCallInfo(AiFeatures.AnswerKeyParsing, examId,
                $"Soru dosyasından soru/seçenek/cevap/puan ayrıştırma (sınav: {exam.QuestionCount} soru, {exam.BookletCount} kitapçık).",
                inputSummary),
            request, ct);

        var parsed = AiJson.Deserialize<ModelOutput>(response.Json);
        var (questions, warnings) = Normalize(parsed, exam);

        return ServiceResult<ParseQuestionFileResponse>.Ok(new ParseQuestionFileResponse(
            examId, Path.GetFileName(fileName), response.Model, response.ModelVersion, questions, warnings));
    }

    internal static (List<ParsedQuestionDto> Questions, List<string> Warnings) Normalize(ModelOutput parsed, Exam exam)
    {
        var warnings = new List<string>();
        var seen = new HashSet<int>();
        var questions = new List<ParsedQuestionDto>();

        foreach (var q in parsed.Questions ?? [])
        {
            if (q.Number is not (>= 1 and <= 200))
            {
                warnings.Add($"Geçersiz soru numarası ({q.Number}) atlandı.");
                continue;
            }

            if (!seen.Add(q.Number))
            {
                warnings.Add($"Soru {q.Number} belgede birden fazla kez bulundu; ilki alındı.");
                continue;
            }

            var notes = new List<string>();
            if (!string.IsNullOrWhiteSpace(q.Note)) notes.Add(q.Note.Trim());

            var answer = NormalizeAnswer(q.Answer, out var answerInvalid);
            if (answerInvalid)
            {
                notes.Add($"Cevap anlaşılamadı (\"{q.Answer}\").");
            }
            else if (answer is null)
            {
                notes.Add("Cevap belgede yok; elle girin.");
            }
            else if (answer.Contains(',') && !exam.AllowMultipleCorrectOptions)
            {
                notes.Add("Birden fazla doğru şık bulundu; sınav ayarında çoklu doğru şık kapalı.");
            }

            decimal? points = q.Points is > 0 and <= 1000 ? Math.Round(q.Points.Value, 2) : null;
            var options = q.Options ?? new ModelOptions();

            questions.Add(new ParsedQuestionDto(
                q.Number,
                string.IsNullOrWhiteSpace(q.Text) ? null : q.Text.Trim(),
                new ParsedQuestionOptionsDto(Clean(options.A), Clean(options.B), Clean(options.C), Clean(options.D), Clean(options.E)),
                answer,
                points,
                q.Unreadable || answerInvalid,
                notes.Count == 0 ? null : string.Join(" ", notes)));
        }

        questions.Sort((a, b) => a.Number.CompareTo(b.Number));

        if (questions.Count == 0)
        {
            warnings.Add("Belgede soru bulunamadı.");
        }
        else if (questions.Count != exam.QuestionCount)
        {
            warnings.Add($"Belgede {questions.Count} soru bulundu; sınav {exam.QuestionCount} soru olarak tanımlı.");
        }

        var missingAnswers = questions.Count(q => q.Answer is null);
        if (missingAnswers > 0)
        {
            warnings.Add($"{missingAnswers} sorunun cevabı okunamadı veya belgede yok — elle girin.");
        }

        if (exam.BookletCount > 1)
        {
            warnings.Add("Ayrıştırılan anahtar A kitapçığı içindir; diğer kitapçıkları kontrol edin.");
        }

        return (questions, warnings);
    }

    /// <summary>"a", "A, C", "AC" → "A" / "A,C"; anything outside A–E is invalid; empty → null.</summary>
    internal static string? NormalizeAnswer(string? raw, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var letters = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var ch in raw.Trim().ToUpperInvariant())
        {
            if (ch is ',' or ' ' or ';' or '/' or '-' or ')' or '(' or '.') continue;
            var s = ch.ToString();
            if (!OptionLetters.Contains(s))
            {
                invalid = true;
                return null;
            }
            letters.Add(s);
        }

        return letters.Count == 0 ? null : string.Join(",", letters);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string BuildPrompt(Exam exam, string? documentText)
    {
        var source = documentText is null
            ? "Soru dosyası ekte PDF olarak verilmiştir."
            : "Soru dosyasının metni aşağıda <belge> etiketleri arasındadır. [görsel] bir resmin, [denklem: ...] bir denklemin yerini gösterir.";

        var prompt = $"""
            Sen bir sınav cevap anahtarı ayrıştırıcısısın. {source}
            Belgedeki her soruyu çıkar: soru numarası, soru metni, A–E seçenekleri, doğru cevap ve puan.
            Kurallar:
            - Asla uydurma. Doğru cevap belgede açıkça yazmıyorsa (ör. cevap anahtarı tablosu, işaretli şık, "Cevap: B") answer = null yap ve note alanında belirt.
            - Puan belgede yazmıyorsa points = null.
            - Okuyamadığın veya emin olmadığın soruda unreadable = true yap ve nedenini note alanına yaz.
            - Görsel, denklem, kod ve tabloları metin içinde olabildiğince koru (denklemleri düz metin olarak yaz, görseller için [görsel] yaz).
            - Birden fazla doğru şık varsa answer alanına "A,C" biçiminde yaz.
            - Seçeneği olmayan sorularda options alanlarını null bırak.
            Sınav {exam.QuestionCount} soru olarak tanımlı; belgede farklı sayıda soru varsa belgede olanları döndür.
            """;

        return documentText is null ? prompt : $"{prompt}\n<belge>\n{documentText}\n</belge>";
    }

    private static readonly JsonObject Schema = AiJson.Obj(new JsonObject
    {
        ["questions"] = AiJson.Arr(AiJson.Obj(new JsonObject
        {
            ["number"] = AiJson.Int(),
            ["text"] = AiJson.Str(nullable: true),
            ["options"] = AiJson.Obj(new JsonObject
            {
                ["A"] = AiJson.Str(nullable: true),
                ["B"] = AiJson.Str(nullable: true),
                ["C"] = AiJson.Str(nullable: true),
                ["D"] = AiJson.Str(nullable: true),
                ["E"] = AiJson.Str(nullable: true)
            }),
            ["answer"] = AiJson.Str(nullable: true),
            ["points"] = AiJson.Num(nullable: true),
            ["unreadable"] = AiJson.Bool(),
            ["note"] = AiJson.Str(nullable: true)
        }, "number", "answer", "unreadable"))
    }, "questions");

    private enum FileKind { Unknown, Pdf, Docx, LegacyDoc }

    private static FileKind DetectKind(string fileName, byte[] bytes)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var isPdf = bytes.Length >= 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F';
        var isZip = bytes.Length >= 2 && bytes[0] == 'P' && bytes[1] == 'K';
        var isOle = bytes.Length >= 4 && bytes[0] == 0xD0 && bytes[1] == 0xCF && bytes[2] == 0x11 && bytes[3] == 0xE0;

        return ext switch
        {
            ".pdf" when isPdf => FileKind.Pdf,
            ".docx" when isZip => FileKind.Docx,
            ".doc" when isOle => FileKind.LegacyDoc,
            ".doc" when isZip => FileKind.Docx,
            _ => FileKind.Unknown
        };
    }

    private static ServiceResult<ParseQuestionFileResponse> Invalid(string message) =>
        ServiceResult<ParseQuestionFileResponse>.Fail(ServiceErrorType.Validation, message);

    internal sealed class ModelOutput
    {
        public List<ModelQuestion>? Questions { get; set; }
    }

    internal sealed class ModelQuestion
    {
        public int Number { get; set; }
        public string? Text { get; set; }
        public ModelOptions? Options { get; set; }
        public string? Answer { get; set; }
        public decimal? Points { get; set; }
        public bool Unreadable { get; set; }
        public string? Note { get; set; }
    }

    internal sealed class ModelOptions
    {
        public string? A { get; set; }
        public string? B { get; set; }
        public string? C { get; set; }
        public string? D { get; set; }
        public string? E { get; set; }
    }
}
