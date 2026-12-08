namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Kurumsal rol: FacultyManagement → FacultyId dolu; DepartmentHead → DepartmentId dolu.</summary>
public class UserRoleAssignment
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public OrgRole Role { get; set; }
    public int? FacultyId { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public int AssignedById { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    public int? RevokedById { get; set; }
}
