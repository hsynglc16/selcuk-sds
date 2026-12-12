using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class LearningOutcomeSetConfiguration : IEntityTypeConfiguration<LearningOutcomeSet>
{
    public void Configure(EntityTypeBuilder<LearningOutcomeSet> b)
    {
        b.ToTable("LearningOutcomeSets");
        b.HasKey(x => x.Id);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne(x => x.Course).WithMany(c => c.OutcomeSets).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BolognaImportBatch>().WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.CourseId, x.VersionNo }).IsUnique();
    }
}

public sealed class ExamOutcomeMappingConfiguration : IEntityTypeConfiguration<ExamOutcomeMapping>
{
    public void Configure(EntityTypeBuilder<ExamOutcomeMapping> b)
    {
        b.ToTable("ExamOutcomeMappings");
        b.HasKey(x => x.Id);
        b.Property(x => x.MappedQuestionNumbersJson).HasColumnType("jsonb").IsRequired();
        b.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.LearningOutcome).WithMany().HasForeignKey(x => x.LearningOutcomeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ExamId, x.LearningOutcomeId }).IsUnique();
    }
}

public sealed class BolognaImportBatchConfiguration : IEntityTypeConfiguration<BolognaImportBatch>
{
    public void Configure(EntityTypeBuilder<BolognaImportBatch> b)
    {
        b.ToTable("BolognaImportBatches");
        b.HasKey(x => x.Id);
        b.Property(x => x.ProgramId).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.StartedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AppliedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.DepartmentId)
            .IsUnique()
            .HasFilter($"\"Status\" IN ('{nameof(ImportBatchStatus.Fetching)}', '{nameof(ImportBatchStatus.Ready)}')")
            .HasDatabaseName("UX_BolognaImportBatches_OpenPerDepartment");
    }
}

public sealed class BolognaImportItemConfiguration : IEntityTypeConfiguration<BolognaImportItem>
{
    public void Configure(EntityTypeBuilder<BolognaImportItem> b)
    {
        b.ToTable("BolognaImportItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.CourseCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.CourseName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Ects).HasPrecision(4, 1);
        b.Property(x => x.CourseType).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.BolognaCourseId).HasMaxLength(128);
        b.Property(x => x.OutcomesJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.ChangeKind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.DetailStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Decision).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Error).HasMaxLength(500);
        b.Property(x => x.Warning).HasMaxLength(500);
        b.HasOne(x => x.Batch).WithMany(x => x.Items).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Course>().WithMany().HasForeignKey(x => x.MatchedCourseId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.BatchId);
    }
}
