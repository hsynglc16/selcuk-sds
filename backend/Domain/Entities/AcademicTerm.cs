namespace SelcukSDS.Api.Domain.Entities;

public class AcademicTerm
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public Faculty Faculty { get; set; } = null!;

    /// <summary>Örn. 2026-2027</summary>
    public string AcademicYear { get; set; } = string.Empty;

    public TermSeason Season { get; set; }
    public TermStatus Status { get; set; } = TermStatus.Draft;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}
