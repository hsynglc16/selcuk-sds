using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public static class ExamProjections
{
    public static IQueryable<ExamSummaryDto> Summary(IQueryable<Exam> query) =>
        query.Select(e => new ExamSummaryDto(
            e.Id,
            e.OfferingId,
            e.Offering.Course.CourseCode,
            e.Offering.Course.CourseName,
            e.Offering.Term.AcademicYear,
            e.ExamType,
            e.EvaluationType,
            e.MaxScore,
            e.QuestionCount,
            e.BookletCount,
            e.DistributePointsDynamically,
            e.AllowMultipleCorrectOptions,
            e.CurrentStep,
            e.IsCompleted,
            e.Students.Count,
            e.OpticalRecords.Count,
            e.OpticalRecords.Count(r => r.MatchedExamStudentId != null && r.MatchType != MatchType.Unmatched),
            e.OpticalRecords.Count(r => r.MatchedExamStudentId == null || r.MatchType == MatchType.Unmatched),
            e.Questions.Count,
            e.AnswerKeyApprovedAt != null,
            e.BookletCount <= 1 || e.BookletMappingConfirmedAt != null));
}
