using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class AssessmentPlanConfiguration : IEntityTypeConfiguration<AssessmentPlan>
{
    public void Configure(EntityTypeBuilder<AssessmentPlan> b)
    {
        b.ToTable("AssessmentPlans");
        b.HasIndex(x => x.OfferingId).IsUnique();
        b.Property(x => x.LetterGradeRangesJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.BonusMaxPoints).HasPrecision(5, 2).HasDefaultValue(5m);
        b.HasOne(x => x.Offering).WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AssessmentComponentConfiguration : IEntityTypeConfiguration<AssessmentComponent>
{
    public void Configure(EntityTypeBuilder<AssessmentComponent> b)
    {
        b.ToTable("AssessmentComponents");
        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.PlanId, x.Name }).IsUnique();
        b.HasOne(x => x.Plan).WithMany(p => p.Components).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AssessmentComponent>().WithMany().HasForeignKey(x => x.ReplacesComponentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AssessmentComponent>().WithMany().HasForeignKey(x => x.ParentComponentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ComponentScoreConfiguration : IEntityTypeConfiguration<ComponentScore>
{
    public void Configure(EntityTypeBuilder<ComponentScore> b)
    {
        b.ToTable("ComponentScores");
        b.Property(x => x.StudentNumber).HasMaxLength(20).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Score).HasPrecision(6, 2);
        b.HasIndex(x => new { x.ComponentId, x.StudentNumber }).IsUnique();
        b.HasOne(x => x.Component).WithMany(c => c.Scores).HasForeignKey(x => x.ComponentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CourseReportConfiguration : IEntityTypeConfiguration<CourseReport>
{
    public void Configure(EntityTypeBuilder<CourseReport> b)
    {
        b.ToTable("CourseReports");
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.GeneralEvaluation).HasMaxLength(20000);
        b.Property(x => x.AiDraftEvaluation).HasMaxLength(20000);
        b.Property(x => x.AiModel).HasMaxLength(120);
        b.Property(x => x.SubmissionNote).HasMaxLength(1000);
        b.Property(x => x.ReviewNote).HasMaxLength(2000);
        b.HasIndex(x => new { x.OfferingId, x.ExamId }).IsUnique();
        b.HasOne(x => x.Offering).WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
    }
}
