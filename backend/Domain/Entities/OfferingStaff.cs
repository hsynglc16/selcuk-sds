namespace SelcukSDS.Api.Domain.Entities;

public class OfferingStaff
{
    public int Id { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public StaffRole Role { get; set; }
    public int AssignedById { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    public int? RevokedById { get; set; }
}
