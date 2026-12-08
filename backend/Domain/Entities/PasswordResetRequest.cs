namespace SelcukSDS.Api.Domain.Entities;

public class PasswordResetRequest
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public DateTime RequestDate { get; set; } = DateTime.UtcNow;

    public PasswordResetStatus Status { get; set; } = PasswordResetStatus.Pending;

    public int? ProcessedByUserId { get; set; }

    public User? ProcessedByUser { get; set; }

    public DateTime? ProcessedAt { get; set; }
}
