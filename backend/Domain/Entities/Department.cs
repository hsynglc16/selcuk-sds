namespace SelcukSDS.Api.Domain.Entities;

public class Department
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public Faculty Faculty { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Örn. teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans</summary>
    public string? BolognaProgramId { get; set; }
    public DateTime? BolognaSyncedAt { get; set; }
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}
