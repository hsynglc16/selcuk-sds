using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Booklets;

/// <summary>
/// Hoca geri bildirimi madde 9: A, B, C... kitapçıklarında soruların ve seçeneklerin sırası değişebilir. Her kitapçık
/// sorusu A kitapçığındaki karşılığına ve seçenek eşlemesine bağlanır; soru bazlı analiz ve öğrenme çıktısı raporları
/// A kitapçığı numarasına göre tek soru olarak birleştirilir. Son kontrol ve onay öğretim elemanınındır.
/// </summary>
public static class BookletMapping
{
    public const string Identity = "ABCDE";
    private static readonly char[] Letters = ['A', 'B', 'C', 'D', 'E'];

    /// <summary>A kitapçığındaki soru numarası (eşleştirme yoksa kendi numarası).</summary>
    public static int Canonical(ExamQuestion? q, int qNo, int questionCount) =>
        q?.CanonicalQuestionNumber is int c && c >= 1 && c <= questionCount ? c : qNo;

    /// <summary>Bu kitapçıkta işaretlenen seçeneğin A kitapçığındaki karşılığı.</summary>
    public static string ToCanonicalOption(ExamQuestion? q, string option)
    {
        if (q?.OptionMap is not { Length: 5 } map || option.Length != 1)
        {
            return option;
        }

        var idx = Array.IndexOf(Letters, char.ToUpperInvariant(option[0]));
        return idx < 0 ? option : map[idx].ToString();
    }

    public static IReadOnlyList<string> Validate(IReadOnlyList<BookletQuestionMappingDto> items, int bookletCount, int questionCount)
    {
        var errors = new List<string>();
        var booklets = Enumerable.Range(0, bookletCount).Select(i => ((char)('A' + i)).ToString()).ToList();
        foreach (var booklet in booklets.Skip(1))
        {
            var rows = items.Where(i => string.Equals(i.BookletType, booklet, StringComparison.OrdinalIgnoreCase)).ToList();
            if (rows.Count != questionCount || rows.Select(r => r.QuestionNumber).Distinct().Count() != questionCount)
            {
                errors.Add($"{booklet} kitapçığındaki her soru için A kitapçığı karşılığı girilmelidir.");
                continue;
            }

            var canon = rows.Select(r => r.CanonicalQuestionNumber).ToList();
            if (canon.Any(c => c < 1 || c > questionCount))
            {
                errors.Add($"{booklet} kitapçığında A karşılığı 1–{questionCount} arasında olmalıdır.");
            }

            foreach (var dup in canon.GroupBy(c => c).Where(g => g.Count() > 1))
            {
                errors.Add($"{booklet} kitapçığında A kitapçığının {dup.Key}. sorusu birden fazla soruya eşlenmiş.");
            }

            foreach (var r in rows)
            {
                var map = (r.OptionMap ?? string.Empty).Trim().ToUpperInvariant();
                if (map.Length != 5 || map.Distinct().Count() != 5 || map.Any(ch => !Letters.Contains(ch)))
                {
                    errors.Add($"{booklet} kitapçığı {r.QuestionNumber}. soru: seçenek eşlemesi A–E harflerinin bir sıralaması olmalıdır (ör. ABCDE).");
                }
            }
        }

        return errors;
    }
}

public interface IBookletMappingService
{
    Task<ServiceResult<BookletMappingResponse>> GetAsync(int examId, CancellationToken ct = default);
    Task<ServiceResult<BookletMappingResponse>> SaveAsync(int examId, SaveBookletMappingRequest request, CancellationToken ct = default);
}

public sealed class BookletMappingService(AppDbContext db, ICurrentUser currentUser, IAuditLogger audit) : IBookletMappingService
{
    public async Task<ServiceResult<BookletMappingResponse>> GetAsync(int examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<BookletMappingResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var questions = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId)
            .OrderBy(q => q.BookletType).ThenBy(q => q.QuestionNumber).ToListAsync(ct);
        var items = questions.Select(q => new BookletQuestionMappingDto(
            q.BookletType, q.QuestionNumber,
            BookletMapping.Canonical(q, q.QuestionNumber, exam.QuestionCount),
            q.OptionMap ?? BookletMapping.Identity)).ToList();
        var confirmedBy = exam.BookletMappingConfirmedById is int uid
            ? await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct)
            : null;

        return ServiceResult<BookletMappingResponse>.Ok(new BookletMappingResponse(
            exam.Id, exam.BookletCount, exam.QuestionCount,
            exam.BookletCount <= 1 || exam.BookletMappingConfirmedAt != null,
            exam.BookletMappingConfirmedAt, confirmedBy, items));
    }

    public async Task<ServiceResult<BookletMappingResponse>> SaveAsync(int examId, SaveBookletMappingRequest request, CancellationToken ct = default)
    {
        var exam = await db.Exams.Include(e => e.Offering).ThenInclude(o => o.Course).FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ServiceResult<BookletMappingResponse>.Fail(ServiceErrorType.NotFound, "Sınav bulunamadı.");
        }

        var questions = await db.ExamQuestions.Where(q => q.ExamId == examId).ToListAsync(ct);
        if (questions.Count == 0)
        {
            return ServiceResult<BookletMappingResponse>.Fail(ServiceErrorType.Validation, "Önce cevap anahtarını kaydedin.");
        }

        var nonA = request.Items.Where(i => !string.Equals(i.BookletType, "A", StringComparison.OrdinalIgnoreCase)).ToList();
        var errors = BookletMapping.Validate(nonA, exam.BookletCount, exam.QuestionCount);
        if (errors.Count > 0)
        {
            return ServiceResult<BookletMappingResponse>.Fail(ServiceErrorType.Validation, string.Join(" ", errors.Take(5)));
        }

        var byKey = nonA.ToDictionary(i => (i.BookletType.Trim().ToUpperInvariant(), i.QuestionNumber));
        foreach (var q in questions)
        {
            if (string.Equals(q.BookletType, "A", StringComparison.OrdinalIgnoreCase))
            {
                q.CanonicalQuestionNumber = q.QuestionNumber;
                q.OptionMap = null;
            }
            else if (byKey.TryGetValue((q.BookletType.ToUpperInvariant(), q.QuestionNumber), out var m))
            {
                q.CanonicalQuestionNumber = m.CanonicalQuestionNumber;
                var map = m.OptionMap.Trim().ToUpperInvariant();
                q.OptionMap = map == BookletMapping.Identity ? null : map;
            }
        }

        if (request.Confirm)
        {
            exam.BookletMappingConfirmedAt = DateTime.UtcNow;
            exam.BookletMappingConfirmedById = currentUser.UserId;
        }
        else
        {
            exam.BookletMappingConfirmedAt = null;
            exam.BookletMappingConfirmedById = null;
        }

        audit.Record(AuditActions.BookletMappingSaved, nameof(Exam), examId, null,
            new { booklets = exam.BookletCount, confirmed = request.Confirm,
                  reordered = nonA.Count(i => i.CanonicalQuestionNumber != i.QuestionNumber),
                  optionShuffled = nonA.Count(i => i.OptionMap.Trim().ToUpperInvariant() != BookletMapping.Identity) },
            departmentId: exam.Offering.Course.DepartmentId);
        await db.SaveChangesAsync(ct);
        return await GetAsync(examId, ct);
    }
}
