using System.Text;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public interface IMatchingService
{
    Task<ServiceResult<MatchingSummaryResponse>> GetMatchingSummaryAsync(int examId, CancellationToken ct = default);
    Task<ServiceResult<MatchingSummaryResponse>> RunAutomaticMatchAsync(int examId, bool preserveManualMatches = false, CancellationToken ct = default);
    Task<ServiceResult<MatchingSummaryResponse>> ApplyManualMatchAsync(int examId, ManualMatchRequest request, CancellationToken ct = default);
    Task<ServiceResult<MatchingSummaryResponse>> MarkUnmatchedStudentsAbsentAsync(int examId, CancellationToken ct = default);
    Task<ServiceResult<MatchingSummaryResponse>> ConfirmMatchesAsync(int examId, ConfirmMatchesRequest request, CancellationToken ct = default);
}

public sealed class MatchingService(
    AppDbContext db,
    ILogger<MatchingService> logger) : IMatchingService
{
    public async Task<ServiceResult<MatchingSummaryResponse>> GetMatchingSummaryAsync(int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .AsNoTracking()
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var opticalRecords = await db.OpticalRecords
            .AsNoTracking()
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        return ServiceResult<MatchingSummaryResponse>.Ok(BuildSummary(exam, students, opticalRecords));
    }

    public async Task<ServiceResult<MatchingSummaryResponse>> RunAutomaticMatchAsync(
        int examId, bool preserveManualMatches = false, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var records = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        MatchRecordsInMemory(students, records, preserveManualMatches);

        if (exam.CurrentStep < 3)
        {
            exam.CurrentStep = 3;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Sınav {ExamId} için otomatik eşleştirme tamamlandı (Exact: {Exact}, Fuzzy: {Fuzzy}, Unmatched: {Unmatched}).",
            examId,
            records.Count(r => r.MatchType == MatchType.Exact),
            records.Count(r => r.MatchType == MatchType.Fuzzy),
            records.Count(r => r.MatchType == MatchType.Unmatched));

        return ServiceResult<MatchingSummaryResponse>.Ok(BuildSummary(exam, students, records));
    }

    public async Task<ServiceResult<MatchingSummaryResponse>> ApplyManualMatchAsync(
        int examId, ManualMatchRequest request, CancellationToken ct = default)
    {
        if (request.ResetAll)
        {
            return await RunAutomaticMatchAsync(examId, preserveManualMatches: false, ct);
        }

        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var items = new List<ManualMatchItem>();
        if (request.Matches is { Count: > 0 })
        {
            items.AddRange(request.Matches);
        }

        if (request.OpticalRecordId.HasValue)
        {
            items.Add(new ManualMatchItem
            {
                OpticalRecordId = request.OpticalRecordId.Value,
                ExamStudentId = request.ExamStudentId
            });
        }

        if (items.Count == 0)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(
                ServiceErrorType.Validation,
                "Eşleştirilecek kayıt belirtilmedi veya ResetAll=true gönderilmedi.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);
        var studentById = students.ToDictionary(s => s.Id);

        var records = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);
        var recordById = records.ToDictionary(r => r.Id);

        foreach (var item in items)
        {
            if (!recordById.TryGetValue(item.OpticalRecordId, out var record))
            {
                return ServiceResult<MatchingSummaryResponse>.Fail(
                    ServiceErrorType.NotFound,
                    $"Optik kayıt bulunamadı (Id: {item.OpticalRecordId}).");
            }

            if (item.ExamStudentId is not null && OpticalMarks.IsAnswerKeyRow(record))
            {
                return ServiceResult<MatchingSummaryResponse>.Fail(
                    ServiceErrorType.Validation,
                    "Bu optik satır cevap anahtarı satırıdır; bir öğrenciyle eşleştirilemez.");
            }

            if (item.ExamStudentId is null)
            {
                record.MatchedExamStudentId = null;
                record.MatchType = MatchType.Unmatched;
                continue;
            }

            if (!studentById.TryGetValue(item.ExamStudentId.Value, out var matchedStudent))
            {
                return ServiceResult<MatchingSummaryResponse>.Fail(
                    ServiceErrorType.NotFound,
                    $"Öğrenci kaydı bu sınava ait değil veya bulunamadı (Id: {item.ExamStudentId.Value}).");
            }

            // Aynı öğrenciye bağlı başka bir optik kayıt varsa bağlantısını kaldır
            foreach (var other in records.Where(r => r.Id != record.Id && r.MatchedExamStudentId == item.ExamStudentId.Value))
            {
                other.MatchedExamStudentId = null;
                other.MatchType = MatchType.Unmatched;
            }

            // Daha önce sınava girmedi (-1) olarak işaretlendiyse eşleşince sıfırla ki puanı hesaplansın
            if (matchedStudent.RawScore < 0m || matchedStudent.FinalExamScore < 0m)
            {
                matchedStudent.RawScore = null;
                matchedStudent.FinalExamScore = null;
            }

            record.MatchedExamStudentId = item.ExamStudentId.Value;
            record.MatchType = MatchType.Manual;
        }

        if (exam.CurrentStep < 3)
        {
            exam.CurrentStep = 3;
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<MatchingSummaryResponse>.Ok(BuildSummary(exam, students, records));
    }

    public async Task<ServiceResult<MatchingSummaryResponse>> MarkUnmatchedStudentsAbsentAsync(
        int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var records = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var matchedStudentIds = records
            .Where(r => r.MatchedExamStudentId.HasValue && r.MatchType != MatchType.Unmatched)
            .Select(r => r.MatchedExamStudentId!.Value)
            .ToHashSet();

        int markedCount = 0;
        foreach (var student in students)
        {
            if (!matchedStudentIds.Contains(student.Id))
            {
                student.RawScore = -1m;
                student.FinalExamScore = -1m;
                markedCount++;
            }
        }

        if (exam.CurrentStep < 3)
        {
            exam.CurrentStep = 3;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Sınav {ExamId} için eşleşmeyen {MarkedCount} öğrenci sınava girmedi (-1) olarak işaretlendi.",
            examId,
            markedCount);

        return ServiceResult<MatchingSummaryResponse>.Ok(BuildSummary(exam, students, records));
    }

    public async Task<ServiceResult<MatchingSummaryResponse>> ConfirmMatchesAsync(
        int examId, ConfirmMatchesRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var students = await db.ExamStudents
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.StudentNumber)
            .ToListAsync(ct);

        var records = await db.OpticalRecords
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var (approved, rejected) = ApplyConfirmations(records, request);
        if (approved == 0 && rejected == 0)
        {
            return ServiceResult<MatchingSummaryResponse>.Fail(
                ServiceErrorType.Validation, "Onaylanacak veya reddedilecek bekleyen eşleşme bulunamadı.");
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Sınav {ExamId}: {Approved} şüpheli eşleşme onaylandı, {Rejected} reddedildi.", examId, approved, rejected);

        return ServiceResult<MatchingSummaryResponse>.Ok(BuildSummary(exam, students, records));
    }

    /// <summary>Approves (→ Fuzzy) or rejects (→ Unmatched) pending proposals. Only FuzzyPending rows are touched.</summary>
    public static (int Approved, int Rejected) ApplyConfirmations(
        IReadOnlyList<OpticalRecord> records, ConfirmMatchesRequest request)
    {
        var approveIds = (request.ApproveIds ?? []).ToHashSet();
        var rejectIds = (request.RejectIds ?? []).ToHashSet();
        int approved = 0, rejected = 0;

        foreach (var record in records.Where(r => r.MatchType == MatchType.FuzzyPending))
        {
            if (rejectIds.Contains(record.Id))
            {
                record.MatchedExamStudentId = null;
                record.MatchType = MatchType.Unmatched;
                rejected++;
            }
            else if (request.ApproveAll || approveIds.Contains(record.Id))
            {
                record.MatchType = record.MatchedExamStudentId.HasValue ? MatchType.Fuzzy : MatchType.Unmatched;
                approved++;
            }
        }

        return (approved, rejected);
    }

    /// <summary>
    /// Saf bellek içi eşleştirme algoritması:
    /// 1) Exact Match: StudentNumber.Trim() == ParsedStudentNumber.Trim()
    /// 2) Fuzzy Match: Öğrenci No Hamming/Levenshtein mesafesi &lt;= 1 VEYA normalize edilmiş Türkçe ad-soyad eşleşmesi.
    /// </summary>
    public static void MatchRecordsInMemory(
        IReadOnlyList<ExamStudent> students,
        IReadOnlyList<OpticalRecord> records,
        bool preserveManualMatches = false)
    {
        var matchedStudentIds = new HashSet<int>();

        if (!preserveManualMatches)
        {
            foreach (var student in students)
            {
                if (student.RawScore < 0m || student.FinalExamScore < 0m)
                {
                    student.RawScore = null;
                    student.FinalExamScore = null;
                }
            }
        }

        foreach (var record in records)
        {
            if (preserveManualMatches && record.MatchType == MatchType.Manual && record.MatchedExamStudentId.HasValue)
            {
                matchedStudentIds.Add(record.MatchedExamStudentId.Value);
                continue;
            }

            record.MatchedExamStudentId = null;
            record.MatchType = MatchType.Unmatched;
        }

        // Answer-key rows (all-zero number, no name) are never student rows.
        var keyRowIds = records.Where(OpticalMarks.IsAnswerKeyRow).Select(r => r.Id).ToHashSet();

        var studentByExactNo = students
            .Where(s => !matchedStudentIds.Contains(s.Id) && !string.IsNullOrWhiteSpace(s.StudentNumber))
            .GroupBy(s => s.StudentNumber.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1. AŞAMA: EXACT MATCH
        foreach (var record in records)
        {
            if (record.MatchedExamStudentId.HasValue || keyRowIds.Contains(record.Id))
            {
                continue;
            }

            var parsedNo = (record.ParsedStudentNumber ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(parsedNo))
            {
                continue;
            }

            if (studentByExactNo.TryGetValue(parsedNo, out var exactStudent) &&
                !matchedStudentIds.Contains(exactStudent.Id))
            {
                record.MatchedExamStudentId = exactStudent.Id;
                record.MatchType = MatchType.Exact;
                matchedStudentIds.Add(exactStudent.Id);
            }
        }

        // 2. AŞAMA: FUZZY MATCH (Numara mesafesi <= 1 VEYA normalize Türkçe ad-soyad eşleşmesi)
        foreach (var record in records)
        {
            if (record.MatchedExamStudentId.HasValue || keyRowIds.Contains(record.Id))
            {
                continue;
            }

            var parsedNo = (record.ParsedStudentNumber ?? string.Empty).Trim();
            var parsedNameNorm = NormalizeTurkishName(record.ParsedName);

            ExamStudent? bestCandidate = null;
            int bestPriority = int.MaxValue; // Düşük değer daha yüksek öncelik: 1=Hem No<=1 hem İsim, 2=No<=1, 3=Tam İsim, 4=Kısaltılmış/Yakın İsim

            foreach (var student in students)
            {
                if (matchedStudentIds.Contains(student.Id))
                {
                    continue;
                }

                var studentNo = (student.StudentNumber ?? string.Empty).Trim();
                var studentNameNorm = NormalizeTurkishName(student.FullName);

                bool numberClose = IsStudentNumberFuzzyMatch(studentNo, parsedNo);
                int nameMatchLevel = GetNameMatchLevel(studentNameNorm, parsedNameNorm);

                int? candidatePriority = (numberClose, nameMatchLevel) switch
                {
                    (true, > 0) => 1,
                    (true, 0) => 2,
                    (false, 1) => 3,
                    (false, 2) => 4,
                    _ => null
                };

                if (candidatePriority.HasValue && candidatePriority.Value < bestPriority)
                {
                    bestPriority = candidatePriority.Value;
                    bestCandidate = student;
                }
            }

            if (bestCandidate is not null)
            {
                // Suspicious match: proposed only, never merged without user approval.
                record.MatchedExamStudentId = bestCandidate.Id;
                record.MatchType = MatchType.FuzzyPending;
                matchedStudentIds.Add(bestCandidate.Id);
            }
        }

        foreach (var student in students)
        {
            if (matchedStudentIds.Contains(student.Id) && (student.RawScore < 0m || student.FinalExamScore < 0m))
            {
                student.RawScore = null;
                student.FinalExamScore = null;
            }
        }
    }

    /// <summary>
    /// Öğrenci numarasının Hamming veya Levenshtein düzenleme mesafesi &lt;= 1 ise (ve tam eşleşme değilse) true döner.
    /// Örn: sınıf listesinde "20210009", optikte "30210009" → mesafe 1.
    /// </summary>
    public static bool IsStudentNumberFuzzyMatch(string classStudentNo, string opticalStudentNo)
    {
        var a = (classStudentNo ?? string.Empty).Trim();
        var b = (opticalStudentNo ?? string.Empty).Trim();

        if (a.Length < 3 || b.Length < 3)
        {
            return false;
        }

        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        if (a.Length == b.Length)
        {
            return HammingDistance(a, b) <= 1;
        }

        return LevenshteinDistance(a, b) <= 1;
    }

    /// <summary>
    /// Türkçe karakterleri (ı/İ/ğ/ü/ş/ö/ç) kanonik büyük harfe dönüştürür ve fazla boşlukları temizler.
    /// </summary>
    public static string NormalizeTurkishName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(name.Length);
        bool lastWasSpace = true;

        foreach (var ch in name.Trim())
        {
            char mapped = ch switch
            {
                'ı' or 'I' or 'İ' or 'i' => 'I',
                'ğ' or 'Ğ' => 'G',
                'ü' or 'Ü' => 'U',
                'ş' or 'Ş' => 'S',
                'ö' or 'Ö' => 'O',
                'ç' or 'Ç' => 'C',
                'â' or 'Â' => 'A',
                'î' or 'Î' => 'I',
                'û' or 'Û' => 'U',
                _ when char.IsLetter(ch) => char.ToUpperInvariant(ch),
                _ when char.IsWhiteSpace(ch) => ' ',
                _ => '\0'
            };

            if (mapped == ' ')
            {
                if (!lastWasSpace)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
            }
            else if (mapped != '\0')
            {
                sb.Append(mapped);
                lastWasSpace = false;
            }
        }

        return sb.ToString().Trim();
    }

    /// <summary>
    /// 0 = eşleşmiyor, 1 = tam normalize ad-soyad eşleşmesi, 2 = optik alan uzunluğu kesmesi veya 1 harf farkı.
    /// </summary>
    private static int GetNameMatchLevel(string normalizedClassStudentName, string normalizedOpticalName)
    {
        if (normalizedClassStudentName.Length < 3 || normalizedOpticalName.Length < 3)
        {
            return 0;
        }

        if (string.Equals(normalizedClassStudentName, normalizedOpticalName, StringComparison.Ordinal))
        {
            return 1;
        }

        // Boşluksuz karşılaştırma (optikte ad-soyad bitişik kodlanmış olabilir)
        var compactClass = normalizedClassStudentName.Replace(" ", string.Empty, StringComparison.Ordinal);
        var compactOptical = normalizedOpticalName.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (compactClass.Length >= 5 && string.Equals(compactClass, compactOptical, StringComparison.Ordinal))
        {
            return 1;
        }

        // Optik formda ad-soyad alanı (örn. 21 karakter) uzun isimleri kesebilir
        if (normalizedOpticalName.Length >= 8 &&
            normalizedClassStudentName.StartsWith(normalizedOpticalName, StringComparison.Ordinal))
        {
            return 2;
        }

        // 1 harf kodlama hatası
        if (normalizedClassStudentName.Length >= 5 &&
            normalizedOpticalName.Length >= 5 &&
            LevenshteinDistance(normalizedClassStudentName, normalizedOpticalName) <= 1)
        {
            return 2;
        }

        return 0;
    }

    public static int HammingDistance(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return int.MaxValue;
        }

        int distance = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (char.ToUpperInvariant(a[i]) != char.ToUpperInvariant(b[i]))
            {
                distance++;
            }
        }

        return distance;
    }

    public static int LevenshteinDistance(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int n = a.Length;
        int m = b.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        Span<int> prev = m + 1 <= 256 ? stackalloc int[m + 1] : new int[m + 1];
        Span<int> curr = m + 1 <= 256 ? stackalloc int[m + 1] : new int[m + 1];

        for (int j = 0; j <= m; j++)
        {
            prev[j] = j;
        }

        for (int i = 1; i <= n; i++)
        {
            curr[0] = i;
            char ca = char.ToUpperInvariant(a[i - 1]);

            for (int j = 1; j <= m; j++)
            {
                char cb = char.ToUpperInvariant(b[j - 1]);
                int cost = ca == cb ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }

            curr.CopyTo(prev);
        }

        return prev[m];
    }

    private static MatchingSummaryResponse BuildSummary(
        Exam exam,
        IReadOnlyList<ExamStudent> students,
        IReadOnlyList<OpticalRecord> records)
    {
        var studentById = students.ToDictionary(s => s.Id);
        var recordByStudentId = records
            .Where(r => r.MatchedExamStudentId.HasValue)
            .GroupBy(r => r.MatchedExamStudentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var opticalDtos = records
            .Select((r, idx) =>
            {
                ExamStudent? matched = r.MatchedExamStudentId.HasValue && studentById.TryGetValue(r.MatchedExamStudentId.Value, out var s)
                    ? s
                    : null;

                return new OpticalPreviewItemDto(
                    r.Id,
                    idx + 1,
                    r.RawLine,
                    r.ParsedStudentNumber,
                    r.ParsedName,
                    r.ParsedExamType,
                    r.BookletType,
                    r.RawAnswers,
                    r.MatchedExamStudentId,
                    matched?.StudentNumber,
                    matched?.FullName,
                    r.MatchType,
                    OpticalMarks.IsAnswerKeyRow(r));
            })
            .ToList();

        var studentDtos = students
            .Select(s =>
            {
                recordByStudentId.TryGetValue(s.Id, out var matchedRecord);
                return new ExamStudentDto(
                    s.Id,
                    s.StudentNumber,
                    s.FullName,
                    s.RawScore,
                    s.ProjectScore,
                    s.BonusScore,
                    s.ManualAdjustment,
                    s.FinalExamScore,
                    matchedRecord?.BookletType,
                    matchedRecord?.MatchType);
            })
            .ToList();

        int exactCount = records.Count(r => r.MatchType == MatchType.Exact && r.MatchedExamStudentId.HasValue);
        int fuzzyCount = records.Count(r => r.MatchType == MatchType.Fuzzy && r.MatchedExamStudentId.HasValue);
        int manualCount = records.Count(r => r.MatchType == MatchType.Manual && r.MatchedExamStudentId.HasValue);
        int pendingCount = records.Count(r => r.MatchType == MatchType.FuzzyPending && r.MatchedExamStudentId.HasValue);
        int keyRowCount = records.Count(OpticalMarks.IsAnswerKeyRow);
        int unmatchedOptical = records.Count(r =>
            (!r.MatchedExamStudentId.HasValue || r.MatchType == MatchType.Unmatched) && !OpticalMarks.IsAnswerKeyRow(r));
        int unmatchedStudents = students.Count(s => !recordByStudentId.ContainsKey(s.Id));

        return new MatchingSummaryResponse(
            exam.Id,
            exam.CurrentStep,
            students.Count,
            records.Count,
            exactCount,
            fuzzyCount,
            manualCount,
            unmatchedOptical,
            unmatchedStudents,
            opticalDtos,
            studentDtos,
            pendingCount,
            keyRowCount);
    }
}
