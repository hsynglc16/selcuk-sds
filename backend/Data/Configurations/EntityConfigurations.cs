using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);

        b.Property(x => x.PersonnelId).HasMaxLength(20).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Title).HasMaxLength(100);
        b.Property(x => x.Email).HasMaxLength(150).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.SecurityStamp).HasMaxLength(64).IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasOne(x => x.HomeDepartment).WithMany().HasForeignKey(x => x.HomeDepartmentId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.PersonnelId).IsUnique();
    }
}

public sealed class PasswordResetRequestConfiguration : IEntityTypeConfiguration<PasswordResetRequest>
{
    public void Configure(EntityTypeBuilder<PasswordResetRequest> b)
    {
        b.ToTable("PasswordResetRequests");
        b.HasKey(x => x.Id);

        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        b.HasOne(x => x.User)
            .WithMany(u => u.PasswordResetRequests)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.ProcessedByUser)
            .WithMany()
            .HasForeignKey(x => x.ProcessedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        b.HasIndex(x => new { x.Status, x.RequestDate });
    }
}

public sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> b)
    {
        b.ToTable("Courses");
        b.HasKey(x => x.Id);

        b.Property(x => x.CourseCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.CourseName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Ects).HasPrecision(4, 1);
        b.Property(x => x.BolognaCourseId).HasMaxLength(128);
        b.Property(x => x.CourseType).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.IsActiveInCatalog).HasDefaultValue(true);

        b.HasOne(x => x.Department)
            .WithMany(d => d.Courses)
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.DepartmentId, x.CourseCode }).IsUnique();
    }
}

public sealed class OpticalFormSettingConfiguration : IEntityTypeConfiguration<OpticalFormSetting>
{
    public void Configure(EntityTypeBuilder<OpticalFormSetting> b)
    {
        b.ToTable("OpticalFormSettings");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.IsActive).IsRequired();
    }
}

public sealed class GradingRuleConfiguration : IEntityTypeConfiguration<GradingRule>
{
    public void Configure(EntityTypeBuilder<GradingRule> b)
    {
        b.ToTable("GradingRules", t =>
        {
            t.HasCheckConstraint("CK_GradingRules_WeightSum", "\"MidtermWeight\" + \"FinalWeight\" = 100");
            t.HasCheckConstraint("CK_GradingRules_MakeupEqualsFinal", "\"MakeupWeight\" = \"FinalWeight\"");
        });
        b.HasKey(x => x.Id);

        b.Property(x => x.SchemeName).HasMaxLength(100).IsRequired();
        b.Property(x => x.LetterGradeRangesJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.PassThreshold).HasDefaultValue(50);
        b.Property(x => x.OutcomeSuccessThreshold).HasDefaultValue(50);
        b.Property(x => x.Version).HasDefaultValue(1);
    }
}

public sealed class GradingRuleHistoryConfiguration : IEntityTypeConfiguration<GradingRuleHistory>
{
    public void Configure(EntityTypeBuilder<GradingRuleHistory> b)
    {
        b.ToTable("GradingRuleHistory");
        b.HasKey(x => x.Id);
        b.Property(x => x.SnapshotJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.EffectiveFromTermLabel).HasMaxLength(60);
        b.HasIndex(x => x.Version);
    }
}

public sealed class ExamConfiguration : IEntityTypeConfiguration<Exam>
{
    public void Configure(EntityTypeBuilder<Exam> b)
    {
        b.ToTable("Exams", t =>
        {
            t.HasCheckConstraint("CK_Exams_CurrentStep", "\"CurrentStep\" BETWEEN 1 AND 5");
            t.HasCheckConstraint("CK_Exams_QuestionCount", "\"QuestionCount\" > 0");
            t.HasCheckConstraint("CK_Exams_BookletCount", "\"BookletCount\" BETWEEN 1 AND 26");
            t.HasCheckConstraint("CK_Exams_MaxScore", "\"MaxScore\" > 0");
        });
        b.HasKey(x => x.Id);

        b.Property(x => x.ExamType).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.EvaluationType).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.MaxScore).HasPrecision(6, 2);

        b.HasOne(x => x.Offering)
            .WithMany(o => o.Exams)
            .HasForeignKey(x => x.OfferingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir ders açılışının her sınav türünden yalnızca bir kaydı olabilir.
        b.HasIndex(x => new { x.OfferingId, x.ExamType }).IsUnique();
    }
}

public sealed class ExamQuestionConfiguration : IEntityTypeConfiguration<ExamQuestion>
{
    public void Configure(EntityTypeBuilder<ExamQuestion> b)
    {
        b.ToTable("ExamQuestions", t =>
        {
            t.HasCheckConstraint("CK_ExamQuestions_QuestionNumber", "\"QuestionNumber\" >= 1");
            t.HasCheckConstraint("CK_ExamQuestions_PointValue", "\"PointValue\" >= 0");
        });
        b.HasKey(x => x.Id);

        b.Property(x => x.BookletType).HasMaxLength(2).IsRequired();
        b.Property(x => x.CorrectOptions).HasMaxLength(20).IsRequired();
        b.Property(x => x.PointValue).HasPrecision(8, 3);

        b.HasOne(x => x.Exam)
            .WithMany(e => e.Questions)
            .HasForeignKey(x => x.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.ExamId, x.BookletType, x.QuestionNumber }).IsUnique();
    }
}

public sealed class ExamStudentConfiguration : IEntityTypeConfiguration<ExamStudent>
{
    public void Configure(EntityTypeBuilder<ExamStudent> b)
    {
        b.ToTable("ExamStudents");
        b.HasKey(x => x.Id);

        b.Property(x => x.StudentNumber).HasMaxLength(20).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.RawScore).HasPrecision(8, 2);
        b.Property(x => x.ProjectScore).HasPrecision(8, 2);
        b.Property(x => x.BonusScore).HasPrecision(8, 2);
        b.Property(x => x.ManualAdjustment).HasPrecision(8, 2);
        b.Property(x => x.FinalExamScore).HasPrecision(8, 2);
        b.Property(x => x.QuestionScoresJson).HasColumnType("jsonb");

        b.HasOne(x => x.Exam)
            .WithMany(e => e.Students)
            .HasForeignKey(x => x.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.ExamId, x.StudentNumber }).IsUnique();
    }
}

public sealed class ScoreChangeConfiguration : IEntityTypeConfiguration<ScoreChange>
{
    public void Configure(EntityTypeBuilder<ScoreChange> b)
    {
        b.ToTable("ScoreChanges");
        b.HasKey(x => x.Id);

        b.Property(x => x.Field).HasMaxLength(30).IsRequired();
        b.Property(x => x.OldValue).HasPrecision(8, 2);
        b.Property(x => x.NewValue).HasPrecision(8, 2);
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();

        b.HasOne(x => x.ExamStudent)
            .WithMany()
            .HasForeignKey(x => x.ExamStudentId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.ExamId, x.ExamStudentId, x.ChangedAt });
    }
}

public sealed class OpticalRecordConfiguration : IEntityTypeConfiguration<OpticalRecord>
{
    public void Configure(EntityTypeBuilder<OpticalRecord> b)
    {
        b.ToTable("OpticalRecords");
        b.HasKey(x => x.Id);

        b.Property(x => x.RawLine).IsRequired();
        b.Property(x => x.ParsedStudentNumber).HasMaxLength(20).IsRequired();
        b.Property(x => x.ParsedName).HasMaxLength(150).IsRequired();
        b.Property(x => x.ParsedExamType).HasMaxLength(10).IsRequired();
        b.Property(x => x.BookletType).HasMaxLength(2).IsRequired();
        b.Property(x => x.RawAnswers).IsRequired();
        b.Property(x => x.MatchType).HasConversion<string>().HasMaxLength(20).IsRequired();

        b.HasOne(x => x.Exam)
            .WithMany(e => e.OpticalRecords)
            .HasForeignKey(x => x.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.MatchedExamStudent)
            .WithMany(s => s.OpticalRecords)
            .HasForeignKey(x => x.MatchedExamStudentId)
            .OnDelete(DeleteBehavior.SetNull);

        b.HasIndex(x => new { x.ExamId, x.MatchType });
    }
}

public sealed class LearningOutcomeConfiguration : IEntityTypeConfiguration<LearningOutcome>
{
    public void Configure(EntityTypeBuilder<LearningOutcome> b)
    {
        b.ToTable("LearningOutcomes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        b.HasOne(x => x.Set)
            .WithMany(s => s.Outcomes)
            .HasForeignKey(x => x.LearningOutcomeSetId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LearningOutcomeSetId, x.OrderNo }).IsUnique();
    }
}
