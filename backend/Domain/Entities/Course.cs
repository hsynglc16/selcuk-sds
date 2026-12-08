namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Bölüm kataloğundaki ders (Bologna). Dönemlik açılışı <see cref="CourseOffering"/>'dir.</summary>
public class Course
{
    public int Id { get; set; }

    public int DepartmentId { get; set; }

    public Department Department { get; set; } = null!;

    /// <summary>Örn. BIL301</summary>
    public string CourseCode { get; set; } = string.Empty;

    /// <summary>Örn. Veri Yapıları ve Algoritmalar</summary>
    public string CourseName { get; set; } = string.Empty;

    /// <summary>Yarıyıl (1..12).</summary>
    public int? Semester { get; set; }

    public int? Credit { get; set; }

    public decimal? Ects { get; set; }

    public ICollection<CourseOffering> Offerings { get; set; } = new List<CourseOffering>();

    /// <summary>Bologna detail id (the value in sDgetir('38467')).</summary>
    public string? BolognaCourseId { get; set; }

    public CourseType? CourseType { get; set; }

    public int? TheoryHours { get; set; }

    public int? PracticeHours { get; set; }

    /// <summary>False when the course disappeared from Bologna; it is never deleted.</summary>
    public bool IsActiveInCatalog { get; set; } = true;

    public ICollection<LearningOutcomeSet> OutcomeSets { get; set; } = new List<LearningOutcomeSet>();
}
