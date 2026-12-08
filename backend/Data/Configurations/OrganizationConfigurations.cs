using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data.Configurations;

public sealed class FacultyConfiguration : IEntityTypeConfiguration<Faculty>
{
    public void Configure(EntityTypeBuilder<Faculty> b)
    {
        b.ToTable("Faculties");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.ToTable("Departments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.BolognaProgramId).HasMaxLength(200);
        b.HasOne(x => x.Faculty).WithMany(f => f.Departments).HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.FacultyId, x.Code }).IsUnique();
    }
}

public sealed class AcademicTermConfiguration : IEntityTypeConfiguration<AcademicTerm>
{
    public void Configure(EntityTypeBuilder<AcademicTerm> b)
    {
        b.ToTable("AcademicTerms", t => t.HasCheckConstraint("CK_AcademicTerms_Dates", "\"EndDate\" > \"StartDate\""));
        b.HasKey(x => x.Id);
        b.Property(x => x.AcademicYear).HasMaxLength(9).IsRequired();
        b.Property(x => x.Season).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.FacultyId, x.AcademicYear, x.Season }).IsUnique();
    }
}

public sealed class UserRoleAssignmentConfiguration : IEntityTypeConfiguration<UserRoleAssignment>
{
    public void Configure(EntityTypeBuilder<UserRoleAssignment> b)
    {
        b.ToTable("UserRoleAssignments", t => t.HasCheckConstraint(
            "CK_UserRoleAssignments_Scope",
            "(\"Role\" = 'FacultyManagement' AND \"FacultyId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR " +
            "(\"Role\" = 'DepartmentHead' AND \"DepartmentId\" IS NOT NULL AND \"FacultyId\" IS NULL)"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.HasOne(x => x.User).WithMany(u => u.RoleAssignments).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Faculty>().WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.DepartmentId).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL AND \"Role\" = 'DepartmentHead'")
            .HasDatabaseName("UX_UserRoleAssignments_ActiveDepartmentHead");
        b.HasIndex(x => new { x.UserId, x.RevokedAt });
    }
}

public sealed class CourseOfferingConfiguration : IEntityTypeConfiguration<CourseOffering>
{
    public void Configure(EntityTypeBuilder<CourseOffering> b)
    {
        b.ToTable("CourseOfferings");
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Course).WithMany(c => c.Offerings).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Term).WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.LearningOutcomeSet).WithMany().HasForeignKey(x => x.LearningOutcomeSetId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CourseId, x.TermId }).IsUnique();
    }
}

public sealed class OfferingStaffConfiguration : IEntityTypeConfiguration<OfferingStaff>
{
    public void Configure(EntityTypeBuilder<OfferingStaff> b)
    {
        b.ToTable("OfferingStaff");
        b.HasKey(x => x.Id);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasOne(x => x.Offering).WithMany(o => o.Staff).HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.User).WithMany(u => u.StaffAssignments).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.OfferingId, x.UserId }).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL")
            .HasDatabaseName("UX_OfferingStaff_ActiveMember");
        b.HasIndex(x => new { x.UserId, x.RevokedAt });
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(60).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(60).IsRequired();
        b.Property(x => x.OldValuesJson).HasColumnType("jsonb");
        b.Property(x => x.NewValuesJson).HasColumnType("jsonb");
        b.Property(x => x.Reason).HasMaxLength(1000);
        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => new { x.DepartmentId, x.OccurredAt });
    }
}
