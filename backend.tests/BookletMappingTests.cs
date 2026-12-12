using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Booklets;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>Hoca geri bildirimi madde 9: farklı kitapçıklardaki aynı soru analizde tek soru sayılır.</summary>
public class BookletMappingTests
{
    private static (Exam Exam, List<ExamStudent> Students, List<OpticalRecord> Opticals, List<ExamQuestion> Questions) Setup(bool mapped)
    {
        var exam = new Exam { Id = 1, QuestionCount = 2, BookletCount = 2, MaxScore = 100, EvaluationType = EvaluationType.MultipleChoice };
        var questions = new List<ExamQuestion>
        {
            new() { BookletType = "A", QuestionNumber = 1, PointValue = 50, CorrectOptions = "A" },
            new() { BookletType = "A", QuestionNumber = 2, PointValue = 50, CorrectOptions = "B" },
            // B1 = A2 (seçenekler karışık: B'nin A şıkkı = A'nın B şıkkı); B2 = A1.
            new() { BookletType = "B", QuestionNumber = 1, PointValue = 50, CorrectOptions = "A",
                    CanonicalQuestionNumber = mapped ? 2 : null, OptionMap = mapped ? "BACDE" : null },
            new() { BookletType = "B", QuestionNumber = 2, PointValue = 50, CorrectOptions = "A",
                    CanonicalQuestionNumber = mapped ? 1 : null },
        };
        var students = new List<ExamStudent>
        {
            new() { Id = 10, ExamId = 1, StudentNumber = "1", FullName = "Öğrenci A" },
            new() { Id = 11, ExamId = 1, StudentNumber = "2", FullName = "Öğrenci B" },
        };
        var opticals = new List<OpticalRecord>
        {
            new() { ExamId = 1, BookletType = "A", RawAnswers = "AB", MatchedExamStudentId = 10, MatchType = MatchType.Exact },
            // B kitapçığı: B1 yanlış (C → A kitapçığında C), B2 doğru.
            new() { ExamId = 1, BookletType = "B", RawAnswers = "CA", MatchedExamStudentId = 11, MatchType = MatchType.Exact },
        };
        return (exam, students, opticals, questions);
    }

    [Fact]
    public void Same_question_in_different_booklets_is_counted_once_under_booklet_A_number()
    {
        var (exam, students, opticals, questions) = Setup(mapped: true);
        var analysis = ScoringService.BuildExamAnalysis(exam, students, opticals, questions, []);

        var q1 = analysis.Questions.Single(q => q.QuestionNumber == 1);
        var q2 = analysis.Questions.Single(q => q.QuestionNumber == 2);
        Assert.Equal(2, q1.CorrectCount);
        Assert.Equal(0, q1.IncorrectCount);
        Assert.Equal(1, q2.CorrectCount);
        Assert.Equal(1, q2.IncorrectCount);
        Assert.Equal(1, q2.OptionDistribution.Single(o => o.Option == "B").Count);
        Assert.Equal(1, q2.OptionDistribution.Single(o => o.Option == "C").Count);

        // Puanlama kitapçık bazında doğru kalır.
        Assert.Equal(50m, analysis.Students.Single(s => s.StudentNumber == "2").FinalExamScore);
    }

    [Fact]
    public void Without_mapping_analysis_falls_back_to_booklet_order()
    {
        var (exam, students, opticals, questions) = Setup(mapped: false);
        var analysis = ScoringService.BuildExamAnalysis(exam, students, opticals, questions, []);
        Assert.Equal(1, analysis.Questions.Single(q => q.QuestionNumber == 1).CorrectCount);
    }

    [Fact]
    public void Validation_rejects_duplicate_targets_and_bad_option_maps()
    {
        var errors = BookletMapping.Validate(
        [
            new BookletQuestionMappingDto("B", 1, 1, "ABCDE"),
            new BookletQuestionMappingDto("B", 2, 1, "AABDE"),
        ], bookletCount: 2, questionCount: 2);
        Assert.Contains(errors, e => e.Contains("birden fazla soruya"));
        Assert.Contains(errors, e => e.Contains("seçenek eşlemesi"));
    }

    [Fact]
    public void Option_is_translated_to_booklet_A()
    {
        var q = new ExamQuestion { OptionMap = "CABED" };
        Assert.Equal("C", BookletMapping.ToCanonicalOption(q, "A"));
        Assert.Equal("D", BookletMapping.ToCanonicalOption(q, "E"));
        Assert.Equal("B", BookletMapping.ToCanonicalOption(null, "B"));
    }
}
