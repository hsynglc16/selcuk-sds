using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

// ==================== SINAV GENEL DTO'LARI ====================

public sealed class CreateExamRequest
{
    [Required]
    public ExamType ExamType { get; set; }

    public EvaluationType EvaluationType { get; set; } = EvaluationType.MultipleChoice;

    [Range(1, 1000)]
    public decimal MaxScore { get; set; } = 100m;

    [Range(1, 200)]
    public int QuestionCount { get; set; } = 25;

    [Range(1, 26)]
    public int BookletCount { get; set; } = 1;

    public bool DistributePointsDynamically { get; set; } = true;

    public bool AllowMultipleCorrectOptions { get; set; }
}

public sealed class UpdateEvaluationTypeRequest
{
    [Required]
    public EvaluationType EvaluationType { get; set; }
}

public sealed record ExamSummaryDto(
    int Id,
    int OfferingId,
    string CourseCode,
    string CourseName,
    string AcademicYear,
    ExamType ExamType,
    EvaluationType EvaluationType,
    decimal MaxScore,
    int QuestionCount,
    int BookletCount,
    bool DistributePointsDynamically,
    bool AllowMultipleCorrectOptions,
    int CurrentStep,
    bool IsCompleted,
    int StudentCount,
    int OpticalRecordCount,
    int MatchedCount,
    int UnmatchedCount,
    int QuestionKeyCount,
    bool AnswerKeyApproved = false,
    bool BookletMappingConfirmed = false);

// ==================== ADIM 1: DOSYA YÜKLEME ====================

public sealed record UploadFilesResponse(
    int ExamId,
    int CurrentStep,
    int ImportedStudentCount,
    int ImportedOpticalCount,
    IReadOnlyList<ExamStudentDto> Students,
    IReadOnlyList<OpticalPreviewItemDto> OpticalPreview,
    int? DetectedQuestionCount = null,
    IReadOnlyList<string>? Warnings = null);

public sealed record ExamStudentDto(
    int Id,
    string StudentNumber,
    string FullName,
    decimal? RawScore,
    decimal ProjectScore,
    decimal BonusScore,
    decimal ManualAdjustment,
    decimal? FinalExamScore,
    string? MatchedBookletType,
    MatchType? MatchType);

public sealed record OpticalPreviewItemDto(
    int Id,
    int LineNumber,
    string RawLine,
    string ParsedStudentNumber,
    string ParsedName,
    string ParsedExamType,
    string BookletType,
    string RawAnswers,
    int? MatchedExamStudentId,
    string? MatchedStudentNumber,
    string? MatchedStudentName,
    MatchType MatchType,
    bool IsAnswerKeyRow = false);

// ==================== ADIM 2: CEVAP ANAHTARI ====================

public sealed class SaveAnswerKeyRequest
{
    [Range(1, 1000, ErrorMessage = "Maksimum puan 1 ile 1000 arasında olmalıdır.")]
    public decimal MaxScore { get; set; } = 100m;

    [Range(1, 200, ErrorMessage = "Soru sayısı 1 ile 200 arasında olmalıdır.")]
    public int QuestionCount { get; set; } = 25;

    [Range(1, 26, ErrorMessage = "Kitapçık sayısı 1 ile 26 arasında olmalıdır.")]
    public int BookletCount { get; set; } = 1;

    public bool DistributePointsDynamically { get; set; } = true;

    public bool AllowMultipleCorrectOptions { get; set; }

    /// <summary>Kitapçık bazlı soru/şık tanımları. Boşsa یا da sadece cevap dizgesi gönderilmişse BookletAnswersString kullanılabilir.</summary>
    public List<BookletAnswerKeyInput>? Booklets { get; set; }

    /// <summary>Öğretim elemanı ekranda gösterilen anahtarı kontrol edip onayladı. Onaysız anahtarla puanlama başlatılmaz.</summary>
    public bool Approve { get; set; }
}

public sealed class BookletAnswerKeyInput
{
    /// <summary>"A", "B", ...</summary>
    [Required]
    public string BookletType { get; set; } = "A";

    /// <summary>
    /// İsteğe bağlı: Optikten seçilen satırın ham cevap dizgesi (örn. "ABCDE...").
    /// Questions boşsa bu dizgedeki her karakter ilgili sorunun doğru şıkkı olarak atanır.
    /// </summary>
    public string? RawAnswers { get; set; }

    public List<ExamQuestionInput>? Questions { get; set; }
}

public sealed class ExamQuestionInput
{
    [Range(1, 200)]
    public int QuestionNumber { get; set; }

    /// <summary>DistributePointsDynamically = false ise kullanılır.</summary>
    [Range(0, 1000)]
    public decimal? PointValue { get; set; }

    /// <summary>Örn. "A" veya "A,C". May be empty for a cancelled question.</summary>
    public string CorrectOptions { get; set; } = "A";

    /// <summary>İptal soru: herkese tam puan verilir.</summary>
    public bool IsCancelled { get; set; }

    /// <summary>Karma sınavda açık uçlu soru (doğru şık yok; puan soru soru girilir).</summary>
    public bool IsOpenEnded { get; set; }
}

public sealed record ExamQuestionDto(
    int Id,
    string BookletType,
    int QuestionNumber,
    decimal PointValue,
    string CorrectOptions,
    bool IsCancelled = false,
    int? CanonicalQuestionNumber = null,
    string? OptionMap = null,
    bool IsOpenEnded = false);

public sealed record AnswerKeyResponse(
    int ExamId,
    decimal MaxScore,
    int QuestionCount,
    int BookletCount,
    bool DistributePointsDynamically,
    bool AllowMultipleCorrectOptions,
    int CurrentStep,
    IReadOnlyList<ExamQuestionDto> Questions,
    bool Approved = false,
    DateTime? ApprovedAt = null,
    bool BookletMappingConfirmed = false);

// ==================== KİTAPÇIK EŞLEŞTİRME ====================

/// <summary>Bir kitapçık sorusunun A kitapçığındaki karşılığı ve seçenek eşlemesi.</summary>
public sealed record BookletQuestionMappingDto(
    string BookletType,
    int QuestionNumber,
    int CanonicalQuestionNumber,
    string OptionMap);

public sealed record BookletMappingResponse(
    int ExamId,
    int BookletCount,
    int QuestionCount,
    bool Confirmed,
    DateTime? ConfirmedAt,
    string? ConfirmedBy,
    IReadOnlyList<BookletQuestionMappingDto> Items);

public sealed class SaveBookletMappingRequest
{
    [Required]
    public List<BookletQuestionMappingDto> Items { get; set; } = [];

    /// <summary>Öğretim elemanının son kontrol ve onayı.</summary>
    public bool Confirm { get; set; }
}

// ==================== ADIM 3: EŞLEŞTİRME ====================

public sealed record MatchingSummaryResponse(
    int ExamId,
    int CurrentStep,
    int TotalStudents,
    int TotalOpticalRecords,
    int ExactMatchCount,
    int FuzzyMatchCount,
    int ManualMatchCount,
    int UnmatchedOpticalCount,
    int UnmatchedStudentCount,
    IReadOnlyList<OpticalPreviewItemDto> OpticalRecords,
    IReadOnlyList<ExamStudentDto> Students,
    int PendingMatchCount = 0,
    int AnswerKeyRowCount = 0);

public sealed class ConfirmMatchesRequest
{
    /// <summary>Optical record ids whose pending proposal is approved. Ignored when ConfirmAll is true.</summary>
    public List<int>? ApproveIds { get; set; }

    /// <summary>Optical record ids whose pending proposal is rejected (record becomes unmatched).</summary>
    public List<int>? RejectIds { get; set; }

    /// <summary>Approve every pending proposal of the exam.</summary>
    public bool ApproveAll { get; set; }
}

public sealed class ManualMatchRequest
{
    /// <summary>Sıfırlama istenirse true gönderilir; tüm eşleştirmeler varsayılan otomatik eşleştirmeye döner.</summary>
    public bool ResetAll { get; set; }

    /// <summary>Tekil veya çoklu manuel eşleştirme öğeleri.</summary>
    public List<ManualMatchItem>? Matches { get; set; }

    /// <summary>Tekil kullanım kolaylığı için doğrudan OpticalRecordId.</summary>
    public int? OpticalRecordId { get; set; }

    /// <summary>Tekil kullanım kolaylığı için doğrudan ExamStudentId (null ise eşleşmeyi kaldırır).</summary>
    public int? ExamStudentId { get; set; }
}

public sealed class ManualMatchItem
{
    [Required]
    public int OpticalRecordId { get; set; }

    /// <summary>Eşleştirilecek ExamStudent.Id; null ise eşleşmeyi kaldırır.</summary>
    public int? ExamStudentId { get; set; }
}

// ==================== ADIM 4: PUANLAMA, PROJE VE BONUS ====================

public sealed class BonusScoreRequest
{
    /// <summary>Eklenecek veya atanacak bonus puanı.</summary>
    [Range(-100, 100, ErrorMessage = "Bonus puanı -100 ile 100 arasında olmalıdır.")]
    public decimal BonusScore { get; set; }

    /// <summary>Boş veya null ise sınıftaki tüm öğrencilere uygulanır; doluysa yalnızca seçili öğrencilere uygulanır.</summary>
    public List<int>? StudentIds { get; set; }

    /// <summary>true ise mevcut bonusun üzerine ekler; false (varsayılan) ise bonus puanını bu değere ayarlar.</summary>
    public bool Additive { get; set; }

    /// <summary>Zorunlu değişiklik gerekçesi.</summary>
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public sealed class RevertScoreChangeRequest
{
    /// <summary>Zorunlu geri alma gerekçesi.</summary>
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public sealed record ScoreChangeDto(
    int Id,
    int ExamStudentId,
    string StudentNumber,
    Guid ChangeGroupId,
    string Field,
    string FieldLabel,
    decimal? OldValue,
    decimal? NewValue,
    string Reason,
    string? ChangedBy,
    DateTime ChangedAt,
    bool IsRevert);

public sealed class UpdateStudentScoreRequest
{
    public decimal? RawScore { get; set; }
    public decimal? ProjectScore { get; set; }
    public decimal? BonusScore { get; set; }
    public decimal? ManualAdjustment { get; set; }

    /// <summary>Doğrudan nihai (düzeltilmiş) sınav puanı verilmişse [0, MaxScore] aralığında sınırlandırılır.</summary>
    public decimal? FinalExamScore { get; set; }

    /// <summary>Zorunlu not değişikliği gerekçesi (yönerge §3).</summary>
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public sealed class BatchUpdateStudentScoresRequest
{
    [Required]
    public List<StudentScoreUpdateItem> Items { get; set; } = [];

    /// <summary>Zorunlu not değişikliği gerekçesi (yönerge §3).</summary>
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public sealed class StudentScoreUpdateItem
{
    [Required]
    public int StudentId { get; set; }

    public decimal? ProjectScore { get; set; }
    public decimal? BonusScore { get; set; }
    public decimal? ManualAdjustment { get; set; }
    public decimal? FinalExamScore { get; set; }
}

public sealed record ScoresOverviewResponse(
    int ExamId,
    decimal MaxScore,
    int CurrentStep,
    int StudentCount,
    decimal AverageFinalScore,
    IReadOnlyList<ExamStudentDto> Students);

// ==================== ADIM 5: ÖĞRENME ÇIKTILARI VE TAMAMLAMA ====================

public sealed class CompleteExamRequest
{
    /// <summary>Açık uçlu sınavlarda soru sayısı bu adımda güncellenebilir (1..200).</summary>
    [Range(1, 200)]
    public int? QuestionCount { get; set; }

    /// <summary>Soru eşlemeleri; çıktılar açılışın bağlı olduğu sürümden gelir ve burada değiştirilemez.</summary>
    public List<OutcomeMappingInput>? OutcomeMappings { get; set; }

    /// <summary>Eski biçim (çıktı metni gönderme). Doluysa istek 400 ile reddedilir.</summary>
    public System.Text.Json.JsonElement? LearningOutcomes { get; set; }
}

public sealed class OutcomeMappingInput
{
    [Range(1, int.MaxValue)]
    public int LearningOutcomeId { get; set; }

    /// <summary>Bu çıktıyı ölçen soru numaraları (1..QuestionCount).</summary>
    public List<int> MappedQuestionNumbers { get; set; } = [];

    /// <summary>
    /// Optional relation and point share per mapped question. A question's shares over all outcomes may not exceed 100
    /// (no double counting); questions without an entry split their points equally among their outcomes.
    /// </summary>
    public List<QuestionLinkInput>? QuestionLinks { get; set; }
}

public sealed class QuestionLinkInput
{
    [Range(1, 200)]
    public int QuestionNumber { get; set; }

    public OutcomeRelation Relation { get; set; } = OutcomeRelation.Primary;

    /// <summary>Share of the question's points assigned to this outcome, 0–100.</summary>
    [Range(0, 100)]
    public decimal Share { get; set; }
}

/// <summary>Effective link of one question to one outcome (share already resolved, 0–100).</summary>
public sealed record QuestionLinkDto(int QuestionNumber, OutcomeRelation Relation, decimal Share, bool IsDefaultShare);

public sealed record LearningOutcomeDto(
    int Id,
    string Code,
    int OrderNo,
    string Description,
    IReadOnlyList<int> MappedQuestionNumbers,
    IReadOnlyList<QuestionLinkDto>? QuestionLinks = null);

/// <summary>Analysis input: an outcome of the pinned set with this exam's mapping.</summary>
public sealed record OutcomeWithMapping(
    int Id,
    string Description,
    IReadOnlyList<int> MappedQuestionNumbers,
    IReadOnlyList<QuestionLinkDto>? QuestionLinks = null);

// ==================== SINAV ANALİZ RAPORU ====================

public sealed record HistogramBucketDto(
    string Label,
    int MinInclusive,
    int MaxInclusive,
    int Count,
    decimal Percentage);

public sealed record OptionDistributionDto(
    string Option,
    int Count,
    decimal Percentage,
    bool IsCorrect);

public sealed record QuestionAnalysisDto(
    int QuestionNumber,
    decimal PointValue,
    string CorrectOptions,
    int CorrectCount,
    int IncorrectCount,
    int EmptyCount,
    decimal AccuracyRate,
    IReadOnlyList<OptionDistributionDto> OptionDistribution,
    int MultiMarkCount = 0,
    bool IsCancelled = false,
    decimal? DifficultyIndex = null,
    decimal? DiscriminationIndex = null,
    string? ItemQuality = null);

public sealed record LearningOutcomeAnalysisDto(
    int Id,
    string Description,
    IReadOnlyList<int> MappedQuestionNumbers,
    decimal SuccessRate,
    /// <summary>Points this outcome measures (question points × share); "how the success was computed".</summary>
    decimal MeasuredPoints = 0,
    IReadOnlyList<QuestionLinkDto>? QuestionLinks = null,
    /// <summary>Başarı oranı çıktı eşiğine ulaştı mı; ölçülmeyen çıktıda null.</summary>
    bool? Achieved = null);

public sealed record StudentQuestionAnswerDto(
    int QuestionNumber,
    string GivenAnswer,
    string CorrectOptions,
    bool IsCorrect,
    bool IsEmpty,
    decimal EarnedPoints,
    decimal MaxPoints,
    bool IsMultiMark = false,
    bool IsCancelled = false,
    bool IsOpenEnded = false);

public sealed record StudentExamDetailDto(
    int StudentId,
    string StudentNumber,
    string FullName,
    string? BookletType,
    MatchType? MatchType,
    int CorrectCount,
    int IncorrectCount,
    int EmptyCount,
    decimal RawScore,
    decimal ProjectScore,
    decimal BonusScore,
    decimal ManualAdjustment,
    decimal FinalExamScore,
    IReadOnlyList<StudentQuestionAnswerDto> Answers,
    int MultiMarkCount = 0);

public sealed record ExamAnalysisResponse(
    int ExamId,
    int OfferingId,
    string CourseCode,
    string CourseName,
    string AcademicYear,
    ExamType ExamType,
    decimal MaxScore,
    int QuestionCount,
    bool IsCompleted,
    int TotalStudents,
    int ParticipatedStudents,
    decimal AverageScore,
    decimal SuccessRate,
    decimal MedianScore,
    decimal StandardDeviation,
    decimal MinScore,
    decimal MaxScoreAchieved,
    IReadOnlyList<HistogramBucketDto> Histogram,
    IReadOnlyList<QuestionAnalysisDto> Questions,
    IReadOnlyList<LearningOutcomeAnalysisDto> LearningOutcomes,
    StudentExamDetailDto? SelectedStudent,
    IReadOnlyList<StudentExamDetailDto> Students,
    EvaluationType EvaluationType = EvaluationType.MultipleChoice,
    decimal PassThreshold = 50,
    decimal OutcomeSuccessThreshold = 50);

// ==================== DÖNEM DEĞERLENDİRME (HARF NOTU) ====================

public sealed record TermStudentEvaluationDto(
    string StudentNumber,
    string FullName,
    decimal? MidtermScore,
    decimal? FinalScore,
    decimal? MakeupScore,
    decimal EffectiveFinalScore,
    bool UsedMakeup,
    decimal TermScore,
    string LetterGrade,
    string Status);

public sealed record LetterGradeDistributionDto(
    string Letter,
    int Min,
    int Max,
    int Count,
    decimal Percentage);

public sealed record TermEvaluationResponse(
    int OfferingId,
    string CourseCode,
    string CourseName,
    string AcademicYear,
    int MidtermWeight,
    int FinalWeight,
    int MakeupWeight,
    bool HasMidterm,
    bool HasFinal,
    bool HasMakeup,
    int TotalStudents,
    decimal ClassAverage,
    decimal PassRate,
    IReadOnlyList<LetterGradeDistributionDto> LetterGradeDistribution,
    IReadOnlyList<TermStudentEvaluationDto> Students);
