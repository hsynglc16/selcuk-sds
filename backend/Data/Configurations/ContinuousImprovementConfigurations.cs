using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class ImprovementActionConfiguration : IEntityTypeConfiguration<ImprovementAction>
{
    public void Configure(EntityTypeBuilder<ImprovementAction> b)
    {
        b.ToTable("ImprovementActions");
        b.HasKey(x => x.Id);
        b.Property(x => x.OutcomeCode).HasMaxLength(20);
        b.Property(x => x.Finding).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Action).HasMaxLength(2000).IsRequired();
        b.Property(x => x.EffectNote).HasMaxLength(2000);
        b.Property(x => x.BaselineRate).HasPrecision(5, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Offering).WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ImprovementSuggestion>().WithMany().HasForeignKey(x => x.SourceSuggestionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.CourseId);
    }
}

public sealed class QuestionBankItemConfiguration : IEntityTypeConfiguration<QuestionBankItem>
{
    public void Configure(EntityTypeBuilder<QuestionBankItem> b)
    {
        b.ToTable("QuestionBankItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.Text).HasMaxLength(4000).IsRequired();
        b.Property(x => x.OptionsText).HasMaxLength(4000);
        b.Property(x => x.CorrectAnswer).HasMaxLength(20);
        b.Property(x => x.OutcomeCodes).HasMaxLength(200);
        b.Property(x => x.Points).HasPrecision(6, 2);
        b.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.CourseId);
    }
}

public sealed class QuestionBankUsageConfiguration : IEntityTypeConfiguration<QuestionBankUsage>
{
    public void Configure(EntityTypeBuilder<QuestionBankUsage> b)
    {
        b.ToTable("QuestionBankUsages");
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Item).WithMany(i => i.Usages).HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ItemId, x.ExamId }).IsUnique();
    }
}

public sealed class ErrorLogConfiguration : IEntityTypeConfiguration<ErrorLog>
{
    public void Configure(EntityTypeBuilder<ErrorLog> b)
    {
        b.ToTable("ErrorLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Method).HasMaxLength(10).IsRequired();
        b.Property(x => x.Path).HasMaxLength(500).IsRequired();
        b.Property(x => x.ExceptionType).HasMaxLength(200).IsRequired();
        b.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        b.Property(x => x.TraceId).HasMaxLength(100);
        b.HasIndex(x => x.OccurredAt);
    }
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> b)
    {
        b.ToTable("SystemSettings");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).HasMaxLength(4000).IsRequired();
    }
}
