using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class AiInvocationConfiguration : IEntityTypeConfiguration<AiInvocation>
{
    public void Configure(EntityTypeBuilder<AiInvocation> b)
    {
        b.ToTable("AiInvocations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Feature).HasMaxLength(50).IsRequired();
        b.Property(x => x.Model).HasMaxLength(100).IsRequired();
        b.Property(x => x.ModelVersion).HasMaxLength(100);
        b.Property(x => x.PromptSummary).HasMaxLength(500).IsRequired();
        b.Property(x => x.InputSummary).HasMaxLength(1000).IsRequired();
        b.Property(x => x.ErrorMessage).HasMaxLength(1000);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        // ExamId is kept as a plain value: the log must outlive a deleted exam.
        b.HasIndex(x => x.OccurredAt);
    }
}

public sealed class ImprovementSuggestionConfiguration : IEntityTypeConfiguration<ImprovementSuggestion>
{
    public void Configure(EntityTypeBuilder<ImprovementSuggestion> b)
    {
        b.ToTable("ImprovementSuggestions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Text).HasMaxLength(2000).IsRequired();
        b.Property(x => x.OriginalText).HasMaxLength(2000);
        b.Property(x => x.Metric).HasMaxLength(40);
        b.Property(x => x.RelatedOption).HasMaxLength(5);
        b.Property(x => x.CitedRate).HasPrecision(5, 2);
        b.Property(x => x.InstructorNote).HasMaxLength(2000);
        b.Property(x => x.Model).HasMaxLength(100);
        b.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<LearningOutcome>().WithMany().HasForeignKey(x => x.RelatedOutcomeId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.ExamId);
    }
}
