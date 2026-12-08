# Sub-project 2A — Backend: Bologna Import v2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the hard-coded / fabricated Bologna lookup with a staged, versioned department import (list → details → diff → approve → apply) and move learning outcomes to append-only versioned sets with per-exam mappings.

**Architecture:** Pure units (`BolognaHtmlParser`, `BolognaDiff`) are tested against real HTML fixtures. `BolognaClient` is the only HTTP code. `BolognaImportService` drives the batch; `OutcomeSetService` owns version creation and offering pinning. Controllers stay thin and authorize through `AccessRules`.

**Tech Stack:** ASP.NET Core 8, EF Core 8 + Npgsql (InMemory in tests), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-08-subproject-2-bologna-import-design.md`

**Deviations from the spec (decided while planning):**
- The existing `Permission.ManageCatalogCourses` (head of the target department or faculty management) is reused instead of a new `ManageCatalog` permission. It has exactly the semantics the spec requires.
- Batch concurrency uses an EF concurrency token (`Guid ConcurrencyStamp`) instead of Postgres `xmin`. The behavior is the same and it also works with the InMemory provider used by the tests.
- **Skipping failed details (user decision, 2026-12-08).** A batch only becomes `Ready` when no item is `Pending` or `Failed`, so one detail page that keeps failing would block the whole import. The new endpoint `POST /api/bologna-imports/{id}/skip-failed` excludes the failed rows and moves the batch to `Ready`:
  - Each `Failed` row becomes `IsBlocked`, `Rejected` and `NotApplicable`, with a warning.
  - The catalog stays unchanged for those courses.
  - They can be picked up by the next import.

**Conventions:**
- Run commands from the repo root `C:/Users/hsyng/OneDrive/Masaüstü/selcuk-sds`.
- Backend tests: `dotnet test backend.tests/SelcukSDS.Tests.csproj`.
- There is no git repository: **skip every commit step** unless the user asks for commits.

---

## File structure

| File | Responsibility |
|---|---|
| `backend/Domain/BolognaEnums.cs` (new) | `CourseType`, `OutcomeSetSource`, `ImportBatchStatus`, `ImportChangeKind`, `ImportDetailStatus`, `ImportDecision` |
| `backend/Domain/Entities/LearningOutcomeSet.cs` (new) | Versioned outcome set |
| `backend/Domain/Entities/ExamOutcomeMapping.cs` (new) | Per-exam question mapping |
| `backend/Domain/Entities/BolognaImportBatch.cs` / `BolognaImportItem.cs` (new) | Staged import |
| `backend/Domain/Entities/{Course,LearningOutcome,CourseOffering,Department}.cs` (modify) | New fields |
| `backend/Data/Configurations/BolognaConfigurations.cs` (new) | EF mapping for the new entities |
| `backend/Data/Migrations/*_BolognaImportV2.cs` (generated + hand-edited) | Schema and data migration |
| `backend/Services/Bologna/BolognaHtmlParser.cs` (new) | Pure HTML parsing |
| `backend/Services/Bologna/BolognaDiff.cs` (new) | Pure matching and diff |
| `backend/Services/Bologna/BolognaClient.cs` (new) | HTTP only |
| `backend/Services/Bologna/OutcomeSetService.cs` (new) | Version creation, Draft pinning, Active upgrade |
| `backend/Services/Bologna/BolognaImportService.cs` (new) | Batch workflow |
| `backend/Contracts/BolognaContracts.cs` (new) | DTOs and requests |
| `backend/Controllers/BolognaImportsController.cs` (new) | Import endpoints |
| `backend/Services/BolognaService.cs`, `backend/Contracts/CourseContracts.cs` (delete) | Old lookup |
| `backend/Controllers/{CatalogCourses,Offerings,Departments,Exam}Controller.cs` (modify) | Outcome sets, upgrade, program id, removal of old endpoints |
| `backend/Services/ScoringService.cs`, `backend/Contracts/ExamContracts.cs` (modify) | Outcomes read from the offering's set, with mappings from `ExamOutcomeMapping` |
| `backend.tests/Bologna*Tests.cs`, `OutcomeSetServiceTests.cs` (new) | Tests |

---

### Task 1: Enums and entities

**Files:**
- Create: `backend/Domain/BolognaEnums.cs`, `backend/Domain/Entities/LearningOutcomeSet.cs`, `backend/Domain/Entities/ExamOutcomeMapping.cs`, `backend/Domain/Entities/BolognaImportBatch.cs`, `backend/Domain/Entities/BolognaImportItem.cs`
- Modify: `backend/Domain/Entities/Course.cs`, `LearningOutcome.cs`, `CourseOffering.cs`, `Department.cs`

- [ ] **Step 1: Create the enums**

```csharp
// backend/Domain/BolognaEnums.cs
namespace SelcukSDS.Api.Domain;

public enum CourseType { Compulsory, Elective }

public enum OutcomeSetSource { Bologna, Manual }

public enum ImportBatchStatus { Fetching, Ready, Applied, Discarded }

public enum ImportChangeKind { New, Changed, Unchanged, Removed }

public enum ImportDetailStatus { Pending, Fetched, Failed, NotApplicable }

public enum ImportDecision { Pending, Approved, Rejected }
```

- [ ] **Step 2: Create the new entities**

```csharp
// backend/Domain/Entities/LearningOutcomeSet.cs
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Append-only version of a course's learning outcomes (spec A.5). Never updated after creation.</summary>
public class LearningOutcomeSet
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int VersionNo { get; set; }
    public OutcomeSetSource Source { get; set; }
    public int? ImportBatchId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public ICollection<LearningOutcome> Outcomes { get; set; } = new List<LearningOutcome>();
}
```

```csharp
// backend/Domain/Entities/ExamOutcomeMapping.cs
namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Exam-specific question numbers for one outcome. Interim until QuestionOutcomeLink (sub-project 4).</summary>
public class ExamOutcomeMapping
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int LearningOutcomeId { get; set; }
    public LearningOutcome LearningOutcome { get; set; } = null!;
    public string MappedQuestionNumbersJson { get; set; } = "[]";
}
```

```csharp
// backend/Domain/Entities/BolognaImportBatch.cs
namespace SelcukSDS.Api.Domain.Entities;

public class BolognaImportBatch
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public string ProgramId { get; set; } = string.Empty;
    public ImportBatchStatus Status { get; set; } = ImportBatchStatus.Fetching;
    public int StartedById { get; set; }
    public DateTime StartedAt { get; set; }
    public int? AppliedById { get; set; }
    public DateTime? AppliedAt { get; set; }
    /// <summary>Replaced on every status change; EF rejects a stale write (409 IMPORT_ALREADY_APPLIED).</summary>
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
    public ICollection<BolognaImportItem> Items { get; set; } = new List<BolognaImportItem>();
}
```

```csharp
// backend/Domain/Entities/BolognaImportItem.cs
namespace SelcukSDS.Api.Domain.Entities;

public class BolognaImportItem
{
    public int Id { get; set; }
    public int BatchId { get; set; }
    public BolognaImportBatch Batch { get; set; } = null!;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseName { get; set; } = string.Empty;
    public int? Semester { get; set; }
    public decimal? Ects { get; set; }
    public CourseType? CourseType { get; set; }
    public int? TheoryHours { get; set; }
    public int? PracticeHours { get; set; }
    public string? BolognaCourseId { get; set; }
    /// <summary>JSON string array of outcome texts read from Bologna.</summary>
    public string OutcomesJson { get; set; } = "[]";
    public int? MatchedCourseId { get; set; }
    public ImportChangeKind ChangeKind { get; set; }
    public bool OutcomesChanged { get; set; }
    public ImportDetailStatus DetailStatus { get; set; } = ImportDetailStatus.Pending;
    public string? Error { get; set; }
    public string? Warning { get; set; }
    /// <summary>True for duplicate-code rows: they can never be approved.</summary>
    public bool IsBlocked { get; set; }
    public ImportDecision Decision { get; set; } = ImportDecision.Pending;
}
```

- [ ] **Step 3: Modify the existing entities**

In `Course.cs`, replace `public ICollection<LearningOutcome> LearningOutcomes ...` with the following and add the new fields:

```csharp
    /// <summary>Bologna detail id (the value in sDgetir('38467')).</summary>
    public string? BolognaCourseId { get; set; }

    public CourseType? CourseType { get; set; }

    public int? TheoryHours { get; set; }

    public int? PracticeHours { get; set; }

    /// <summary>False when the course disappeared from Bologna; it is never deleted.</summary>
    public bool IsActiveInCatalog { get; set; } = true;

    public ICollection<LearningOutcomeSet> OutcomeSets { get; set; } = new List<LearningOutcomeSet>();
```

Add `using SelcukSDS.Api.Domain;` at the top of `Course.cs`.

Replace the body of `LearningOutcome.cs`:

```csharp
namespace SelcukSDS.Api.Domain.Entities;

public class LearningOutcome
{
    public int Id { get; set; }
    public int LearningOutcomeSetId { get; set; }
    public LearningOutcomeSet Set { get; set; } = null!;
    /// <summary>Örn. "DÖÇ1".</summary>
    public string Code { get; set; } = string.Empty;
    public int OrderNo { get; set; }
    public string Description { get; set; } = string.Empty;
}
```

In `CourseOffering.cs` add:

```csharp
    /// <summary>Outcome version this offering is pinned to (null when the course has no outcomes yet).</summary>
    public int? LearningOutcomeSetId { get; set; }
    public LearningOutcomeSet? LearningOutcomeSet { get; set; }
```

In `Department.cs` add:

```csharp
    /// <summary>Örn. teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans</summary>
    public string? BolognaProgramId { get; set; }
    public DateTime? BolognaSyncedAt { get; set; }
```

- [ ] **Step 4: Build (errors expected only in code that still uses `LearningOutcome.CourseId` / `MappedQuestionNumbersJson`)**

Run: `dotnet build backend/SelcukSDS.Api.csproj 2>&1 | grep -E "error" | sed -E 's/.*\\backend\\//' | sort -u | head -40`
Expected: errors only in `EntityConfigurations.cs`, `ScoringService.cs`, `CatalogCoursesController.cs`. These are fixed in Tasks 2, 9 and 10. Do not fix them here.

---

### Task 2: EF configuration

**Files:**
- Create: `backend/Data/Configurations/BolognaConfigurations.cs`
- Modify: `backend/Data/Configurations/EntityConfigurations.cs` (`LearningOutcomeConfiguration`, `CourseConfiguration`), `backend/Data/Configurations/OrganizationConfigurations.cs` (`DepartmentConfiguration`, `CourseOfferingConfiguration`), `backend/Data/AppDbContext.cs`

- [ ] **Step 1: Replace `LearningOutcomeConfiguration` in `EntityConfigurations.cs`**

```csharp
public sealed class LearningOutcomeConfiguration : IEntityTypeConfiguration<LearningOutcome>
{
    public void Configure(EntityTypeBuilder<LearningOutcome> b)
    {
        b.ToTable("LearningOutcomes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        b.HasOne(x => x.Set)
            .WithMany(s => s.Outcomes)
            .HasForeignKey(x => x.LearningOutcomeSetId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LearningOutcomeSetId, x.OrderNo }).IsUnique();
    }
}
```

In `CourseConfiguration.Configure` add:

```csharp
        b.Property(x => x.BolognaCourseId).HasMaxLength(20);
        b.Property(x => x.CourseType).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.IsActiveInCatalog).HasDefaultValue(true);
```

- [ ] **Step 2: Add to `DepartmentConfiguration.Configure` and `CourseOfferingConfiguration.Configure`**

```csharp
        // DepartmentConfiguration
        b.Property(x => x.BolognaProgramId).HasMaxLength(200);
```

```csharp
        // CourseOfferingConfiguration
        b.HasOne(x => x.LearningOutcomeSet).WithMany().HasForeignKey(x => x.LearningOutcomeSetId).OnDelete(DeleteBehavior.Restrict);
```

- [ ] **Step 3: Create `BolognaConfigurations.cs`**

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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
        b.HasIndex(x => x.DepartmentId)
            .IsUnique()
            .HasFilter("\"Status\" IN ('Fetching', 'Ready')")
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
        b.Property(x => x.BolognaCourseId).HasMaxLength(20);
        b.Property(x => x.OutcomesJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.ChangeKind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.DetailStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Decision).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Error).HasMaxLength(500);
        b.Property(x => x.Warning).HasMaxLength(500);
        b.HasOne(x => x.Batch).WithMany(x => x.Items).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.BatchId);
    }
}
```

- [ ] **Step 4: Register the DbSets in `AppDbContext.cs`, after `LearningOutcomes`**

```csharp
    public DbSet<LearningOutcomeSet> LearningOutcomeSets => Set<LearningOutcomeSet>();
    public DbSet<ExamOutcomeMapping> ExamOutcomeMappings => Set<ExamOutcomeMapping>();
    public DbSet<BolognaImportBatch> BolognaImportBatches => Set<BolognaImportBatch>();
    public DbSet<BolognaImportItem> BolognaImportItems => Set<BolognaImportItem>();
```

Confirm that the configurations are picked up by `ApplyConfigurationsFromAssembly`: `grep -n "ApplyConfigurations" backend/Data/AppDbContext.cs`. If configurations are registered one by one instead, add the four new ones there.

---

### Task 3: `BolognaHtmlParser` (pure, TDD with real fixtures)

**Files:**
- Create: `backend/Services/Bologna/BolognaHtmlParser.cs`, `backend.tests/BolognaHtmlParserTests.cs`
- Modify: `backend.tests/SelcukSDS.Tests.csproj` (copy the fixtures to the output directory)

- [ ] **Step 1: Copy the fixtures to the output in `SelcukSDS.Tests.csproj`**

```xml
  <ItemGroup>
    <None Include="Fixtures\**\*.html" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

- [ ] **Step 2: Write the failing tests**

```csharp
// backend.tests/BolognaHtmlParserTests.cs
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class BolognaHtmlParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Bologna", name));

    [Fact]
    public void Course_list_reads_all_118_bm_courses_with_semester_ects_and_type()
    {
        var courses = BolognaHtmlParser.ParseCourseList(Fixture("bm-course-list.html"));

        Assert.Equal(118, courses.Count);
        Assert.Equal(118, courses.Select(c => c.Code).Distinct().Count());
        Assert.Equal(44, courses.Count(c => c.CourseType == CourseType.Compulsory));
        Assert.Equal(74, courses.Count(c => c.CourseType == CourseType.Elective));

        var math = courses.Single(c => c.Code == "3301151");
        Assert.Equal("MATEMATİK-1", math.Name);
        Assert.Equal(1, math.Semester);
        Assert.Equal(6m, math.Ects);
        Assert.Equal("38467", math.BolognaCourseId);
        Assert.All(courses, c => Assert.InRange(c.Semester ?? 0, 1, 8));
    }

    [Fact]
    public void Course_detail_reads_hours_and_the_six_outcomes_of_matematik_1()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail(Fixture("bm-detail-38467-matematik1.html"));

        Assert.Equal(4, detail.TheoryHours);
        Assert.Equal(0, detail.PracticeHours);
        Assert.Equal(6, detail.Outcomes.Count);
        Assert.Equal("Temel sayı kümelerini ve çeşitlerini, denklem ve eşitsizlikleri tanımlayabilme", detail.Outcomes[0]);
        Assert.Equal("Türev uygulamaları ile grafik çizimi yapabilme", detail.Outcomes[5]);
    }

    [Fact]
    public void Detail_without_outcome_table_returns_no_outcomes()
    {
        var detail = BolognaHtmlParser.ParseCourseDetail("<html><body><table><tr><td>Ders Adı</td></tr></table></body></html>");
        Assert.Empty(detail.Outcomes);
        Assert.Null(detail.TheoryHours);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Bakım çalışması</body></html>")]
    [InlineData("<table><tr><td><b>12")]
    public void Garbage_list_returns_empty(string html) =>
        Assert.Empty(BolognaHtmlParser.ParseCourseList(html));
}
```

- [ ] **Step 3: Run the tests and verify they fail**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaHtmlParserTests`
Expected: compile error, because `BolognaHtmlParser` is not defined.

- [ ] **Step 4: Implement the parser**

```csharp
// backend/Services/Bologna/BolognaHtmlParser.cs
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

public sealed record BolognaListedCourse(
    string Code, string Name, int? Semester, decimal? Ects, CourseType? CourseType, string BolognaCourseId);

public sealed record BolognaCourseDetail(int? TheoryHours, int? PracticeHours, IReadOnlyList<string> Outcomes);

/// <summary>Parses bologna.selcuk.edu.tr pages. Pure; never invents data: anything unreadable is null/empty.</summary>
public static partial class BolognaHtmlParser
{
    [GeneratedRegex(@"<table[^>]*>(?<t>[\s\S]*?)</table>", RegexOptions.IgnoreCase)]
    private static partial Regex TableRx();
    [GeneratedRegex(@"<tr[^>]*>(?<r>[\s\S]*?)</tr>", RegexOptions.IgnoreCase)]
    private static partial Regex RowRx();
    [GeneratedRegex(@"<td[^>]*>(?<c>[\s\S]*?)</td>", RegexOptions.IgnoreCase)]
    private static partial Regex CellRx();
    [GeneratedRegex(@"D[öo]nem\s*(?<n>\d{1,2})", RegexOptions.IgnoreCase)]
    private static partial Regex SemesterRx();
    [GeneratedRegex(@"<b>\s*(?<v>[^<]+?)\s*</b>", RegexOptions.IgnoreCase)]
    private static partial Regex BoldRx();
    [GeneratedRegex(@"sDgetir\(\s*'(?<id>\d+)'\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex DetailIdRx();
    [GeneratedRegex(@"<a[^>]*sDgetir[^>]*>(?<n>[\s\S]*?)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex AnchorRx();
    [GeneratedRegex(@"<span[^>]*>\s*(?<t>\d{1,2})\s*/\s*(?<p>\d{1,2})\s*</span>", RegexOptions.IgnoreCase)]
    private static partial Regex HoursRx();
    [GeneratedRegex(@"^D\.?\s*[ÖO]\.?\s*[ÇC]\.?\s*\d+\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex OutcomeCodeRx();

    public static IReadOnlyList<BolognaListedCourse> ParseCourseList(string html)
    {
        var result = new List<BolognaListedCourse>();
        if (string.IsNullOrWhiteSpace(html)) return result;

        foreach (Match table in TableRx().Matches(html))
        {
            var tableHtml = table.Groups["t"].Value;
            var semesterMatch = SemesterRx().Match(Text(tableHtml.Split("</thead>", 2)[0]));
            int? semester = semesterMatch.Success ? int.Parse(semesterMatch.Groups["n"].Value, CultureInfo.InvariantCulture) : null;

            foreach (Match row in RowRx().Matches(tableHtml))
            {
                var rowHtml = row.Groups["r"].Value;
                var id = DetailIdRx().Match(rowHtml);
                var cells = CellRx().Matches(rowHtml);
                if (!id.Success || cells.Count < 4) continue;

                var code = Text(cells[0].Groups["c"].Value).Replace(" ", string.Empty).ToUpperInvariant();
                var anchor = AnchorRx().Match(cells[1].Groups["c"].Value);
                var name = Text(anchor.Success ? anchor.Groups["n"].Value : cells[1].Groups["c"].Value);
                if (code.Length < 4 || name.Length == 0) continue;

                var ectsBold = BoldRx().Match(cells[2].Groups["c"].Value);
                decimal? ects = decimal.TryParse(
                    Text(ectsBold.Success ? ectsBold.Groups["v"].Value : cells[2].Groups["c"].Value).Replace(',', '.'),
                    NumberStyles.Number, CultureInfo.InvariantCulture, out var e) ? e : null;

                result.Add(new BolognaListedCourse(code, name, semester, ects, ParseType(Text(cells[3].Groups["c"].Value)), id.Groups["id"].Value));
            }
        }

        return result;
    }

    public static BolognaCourseDetail ParseCourseDetail(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return new BolognaCourseDetail(null, null, []);

        var hours = HoursRx().Match(html);
        int? theory = hours.Success ? int.Parse(hours.Groups["t"].Value, CultureInfo.InvariantCulture) : null;
        int? practice = hours.Success ? int.Parse(hours.Groups["p"].Value, CultureInfo.InvariantCulture) : null;

        var outcomes = new List<string>();
        foreach (Match table in TableRx().Matches(html))
        {
            var tableHtml = table.Groups["t"].Value;
            var head = Fold(Text(tableHtml.Split("</thead>", 2)[0]));
            // Only "DERS ÖĞRENİM ÇIKTILARI"; skip the "... VE PROGRAM ÇIKTILARI İLİŞKİLERİ" matrix.
            if (!head.Contains("DERS OGRENIM CIKTILARI", StringComparison.Ordinal) || head.Contains("PROGRAM", StringComparison.Ordinal))
                continue;

            foreach (Match row in RowRx().Matches(tableHtml))
            {
                var cells = CellRx().Matches(row.Groups["r"].Value);
                if (cells.Count < 2 || !OutcomeCodeRx().IsMatch(Text(cells[0].Groups["c"].Value))) continue;
                var text = Text(cells[1].Groups["c"].Value);
                if (text.Length > 0) outcomes.Add(text);
            }

            break;
        }

        return new BolognaCourseDetail(theory, practice, outcomes);
    }

    private static CourseType? ParseType(string text)
    {
        var folded = Fold(text);
        if (folded.Contains("ZORUNLU", StringComparison.Ordinal)) return CourseType.Compulsory;
        if (folded.Contains("SECMELI", StringComparison.Ordinal)) return CourseType.Elective;
        return null;
    }

    internal static string Text(string html)
    {
        var decoded = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    /// <summary>Upper-case ASCII fold for header/keyword matching only.</summary>
    internal static string Fold(string text) =>
        text.ToUpper(new CultureInfo("tr-TR"))
            .Replace('İ', 'I').Replace('Ğ', 'G').Replace('Ü', 'U').Replace('Ş', 'S').Replace('Ö', 'O').Replace('Ç', 'C');
}
```

- [ ] **Step 5: Run the tests and verify they pass**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaHtmlParserTests`
Expected: 6 passed. If the count of 118 is off, print the parsed codes and compare them with the fixture. Do **not** change the expected numbers: they were counted from the fixture on 2026-12-08.

---

### Task 4: `BolognaDiff` (pure)

**Files:**
- Create: `backend/Services/Bologna/BolognaDiff.cs`, `backend.tests/BolognaDiffTests.cs`

- [ ] **Step 1: Write the failing tests**

```csharp
// backend.tests/BolognaDiffTests.cs
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class BolognaDiffTests
{
    private static BolognaListedCourse Listed(string code, string name = "Veri Yapıları", int? sem = 3, decimal? ects = 5m) =>
        new(code, name, sem, ects, CourseType.Compulsory, "1");

    private static CatalogSnapshot Catalog(int id, string code, string name = "Veri Yapıları", int? sem = 3, decimal? ects = 5m, bool active = true) =>
        new(id, code, name, sem, ects, CourseType.Compulsory, null, null, active);

    [Fact]
    public void Matches_by_normalized_code_and_classifies_new_changed_unchanged_removed()
    {
        var result = BolognaDiff.MatchList(
            [Listed("3301 151"), Listed("3301152", sem: 4), Listed("3301999")],
            [Catalog(1, "3301151"), Catalog(2, "3301152"), Catalog(3, "3301500")]);

        var byCode = result.Items.ToDictionary(i => i.Listed.Code);
        Assert.Equal(ImportChangeKind.Unchanged, byCode["3301151"].Kind);
        Assert.Equal(1, byCode["3301151"].Match!.CourseId);
        Assert.Equal(ImportChangeKind.Changed, byCode["3301152"].Kind);
        Assert.Equal(ImportChangeKind.New, byCode["3301999"].Kind);
        Assert.Equal([3], result.Removed.Select(r => r.CourseId));
    }

    [Fact]
    public void Name_case_and_whitespace_differences_are_not_changes()
    {
        var result = BolognaDiff.MatchList([Listed("3301151", "  VERİ   YAPILARI ")], [Catalog(1, "3301151", "Veri Yapıları")]);
        Assert.Equal(ImportChangeKind.Unchanged, result.Items[0].Kind);
    }

    [Fact]
    public void Inactive_course_listed_again_is_changed_and_inactive_courses_are_not_removed_twice()
    {
        var result = BolognaDiff.MatchList([Listed("3301151")], [Catalog(1, "3301151", active: false), Catalog(2, "3301152", active: false)]);
        Assert.Equal(ImportChangeKind.Changed, result.Items[0].Kind);
        Assert.Empty(result.Removed);
    }

    [Fact]
    public void Duplicate_codes_are_unmatched_and_blocked()
    {
        var result = BolognaDiff.MatchList([Listed("3301151"), Listed("3301151", "Başka")], [Catalog(1, "3301151")]);
        Assert.All(result.Items, i =>
        {
            Assert.Null(i.Match);
            Assert.True(i.IsBlocked);
            Assert.NotNull(i.Warning);
        });
        Assert.Empty(result.Removed); // the catalog course is still listed, just ambiguously
    }

    [Fact]
    public void Outcome_comparison_ignores_spacing_and_case_but_not_order()
    {
        Assert.True(BolognaDiff.SameOutcomes(["Türev  alır", "Limit bulur"], ["TÜREV ALIR", "limit bulur "]));
        Assert.False(BolognaDiff.SameOutcomes(["A çıktısı", "B çıktısı"], ["B çıktısı", "A çıktısı"]));
        Assert.False(BolognaDiff.SameOutcomes(["A çıktısı"], ["A çıktısı", "B çıktısı"]));
    }

    [Fact]
    public void Detail_changes_hours_or_outcomes_turn_unchanged_into_changed()
    {
        var snapshot = new CatalogSnapshot(1, "3301151", "Veri Yapıları", 3, 5m, CourseType.Compulsory, 3, 0, true);
        var listed = Listed("3301151");
        Assert.Equal(ImportChangeKind.Unchanged, BolognaDiff.Classify(listed, snapshot, 3, 0, outcomesChanged: false));
        Assert.Equal(ImportChangeKind.Changed, BolognaDiff.Classify(listed, snapshot, 4, 0, outcomesChanged: false));
        Assert.Equal(ImportChangeKind.Changed, BolognaDiff.Classify(listed, snapshot, 3, 0, outcomesChanged: true));
        Assert.Equal(ImportChangeKind.New, BolognaDiff.Classify(listed, null, 3, 0, outcomesChanged: false));
    }
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaDiffTests`
Expected: compile error, because `BolognaDiff` and `CatalogSnapshot` are not defined.

- [ ] **Step 3: Implement**

```csharp
// backend/Services/Bologna/BolognaDiff.cs
using System.Globalization;
using System.Text.RegularExpressions;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Services.Bologna;

/// <summary>Catalog course as the diff sees it. Hours are null until known.</summary>
public sealed record CatalogSnapshot(
    int CourseId, string CourseCode, string CourseName, int? Semester, decimal? Ects, CourseType? CourseType,
    int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog);

public sealed record ListMatchItem(BolognaListedCourse Listed, CatalogSnapshot? Match, ImportChangeKind Kind, bool IsBlocked, string? Warning);

public sealed record ListMatchResult(IReadOnlyList<ListMatchItem> Items, IReadOnlyList<CatalogSnapshot> Removed);

public static class BolognaDiff
{
    private static readonly CultureInfo Tr = new("tr-TR");

    public static string NormalizeCode(string code) =>
        new string(code.Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray()).ToUpperInvariant();

    public static string NormalizeText(string text) => Regex.Replace(text.Trim(), @"\s+", " ").ToUpper(Tr);

    public static bool SameText(string a, string b) => NormalizeText(a) == NormalizeText(b);

    public static bool SameOutcomes(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == b.Count && a.Zip(b).All(p => SameText(p.First, p.Second));

    public static ListMatchResult MatchList(IReadOnlyList<BolognaListedCourse> listed, IReadOnlyList<CatalogSnapshot> catalog)
    {
        var catalogByCode = catalog.ToDictionary(c => NormalizeCode(c.CourseCode));
        var duplicateCodes = listed.GroupBy(l => NormalizeCode(l.Code)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();

        var items = listed.Select(l =>
        {
            var code = NormalizeCode(l.Code);
            var normalized = l with { Code = code };
            if (duplicateCodes.Contains(code))
            {
                return new ListMatchItem(normalized, null, ImportChangeKind.New, true, "Bologna listesinde bu kod birden fazla kez geçiyor; eşleştirilmedi.");
            }

            catalogByCode.TryGetValue(code, out var match);
            return new ListMatchItem(normalized, match, Classify(normalized, match, match?.TheoryHours, match?.PracticeHours, false), false, null);
        }).ToList();

        var listedCodes = listed.Select(l => NormalizeCode(l.Code)).ToHashSet();
        var removed = catalog.Where(c => c.IsActiveInCatalog && !listedCodes.Contains(NormalizeCode(c.CourseCode))).ToList();
        return new ListMatchResult(items, removed);
    }

    /// <summary>Final classification once detail data (hours, outcome change) is known.</summary>
    public static ImportChangeKind Classify(
        BolognaListedCourse listed, CatalogSnapshot? match, int? theoryHours, int? practiceHours, bool outcomesChanged)
    {
        if (match is null) return ImportChangeKind.New;

        var changed =
            !match.IsActiveInCatalog ||
            !SameText(listed.Name, match.CourseName) ||
            listed.Semester != match.Semester ||
            listed.Ects != match.Ects ||
            listed.CourseType != match.CourseType ||
            theoryHours != match.TheoryHours ||
            practiceHours != match.PracticeHours ||
            outcomesChanged;

        return changed ? ImportChangeKind.Changed : ImportChangeKind.Unchanged;
    }
}
```

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaDiffTests`
Expected: 6 passed.

---

### Task 5: `BolognaClient` and the old service removal

**Files:**
- Create: `backend/Services/Bologna/BolognaClient.cs`
- Delete: `backend/Services/BolognaService.cs`, `backend/Contracts/CourseContracts.cs`
- Modify: `backend/Program.cs:50-55`, `backend/Controllers/CatalogCoursesController.cs`, `backend/Controllers/ExamController.cs`

- [ ] **Step 1: Create the client**

```csharp
// backend/Services/Bologna/BolognaClient.cs
namespace SelcukSDS.Api.Services.Bologna;

public sealed class BolognaUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IBolognaClient
{
    Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct);
    Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct);
}

/// <summary>HTTP access to bologna.selcuk.edu.tr. No caching: every import reads the live site.</summary>
public sealed class BolognaClient(HttpClient http) : IBolognaClient
{
    public const string BaseUrl = "https://bologna.selcuk.edu.tr";

    public Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct) =>
        GetAsync($"{BaseUrl}/tr/Dersler/{Uri.EscapeDataString(programId)}", ct);

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct) =>
        GetAsync($"{BaseUrl}/Home/IDersAyrinti?id={Uri.EscapeDataString(bolognaCourseId)}&lang=tr&programId={Uri.EscapeDataString(programId)}", ct);

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var response = await http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new BolognaUnavailableException($"Bologna HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync(cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new BolognaUnavailableException("Bologna sitesine ulaşılamadı.", ex);
        }
    }
}
```

- [ ] **Step 2: Register the client in `Program.cs`, replacing the `AddHttpClient<IBolognaService, BolognaService>()` block**

```csharp
builder.Services.AddHttpClient<IBolognaClient, BolognaClient>(client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SelcukSDS-BolognaClient/2.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        AllowAutoRedirect = true
    });
builder.Services.AddScoped<IOutcomeSetService, OutcomeSetService>();
builder.Services.AddScoped<IBolognaImportService, BolognaImportService>();
```

Add `using SelcukSDS.Api.Services.Bologna;`. The two service registrations will compile once Tasks 7 and 8 exist.

- [ ] **Step 3: Remove the old lookup**
- Delete `backend/Services/BolognaService.cs` and `backend/Contracts/CourseContracts.cs`.
- In `CatalogCoursesController`:
  - Remove the `IBolognaService bologna` constructor parameter.
  - Remove the `LookupBolognaOutcomes` action.
  - Remove `AddInitialOutcomesAsync` and its call in `Create`.
  - Remove `using System.Text.Json;` if it is now unused.
- In `ExamController`:
  - Remove the `GetExamBolognaOutcomes` action.
  - Remove the `bolognaService` constructor parameter / field and the `NullLogger<BolognaService>` usage.
  - Find every reference with `grep -n "bologna" -i backend/Controllers/ExamController.cs`.
- Remove these with `grep -rn "IBolognaService\|BolognaCourseOutcomesResponse" backend backend.tests --include=*.cs`. The command must return nothing.

---

### Task 6: Contracts and error codes

**Files:**
- Create: `backend/Contracts/BolognaContracts.cs`
- Modify: `backend/Common/ErrorCodes.cs`, `backend/Common/ServiceResult.cs`, `backend/Common/ApiControllerBase.cs`, `backend/Services/Audit/AuditActions.cs`, `backend/Services/Access/Permission.cs`, `backend/Services/Access/AccessRules.cs`

- [ ] **Step 1: Add the error codes and audit actions**

```csharp
// ErrorCodes.cs: add
    public const string BolognaProgramMissing = "BOLOGNA_PROGRAM_MISSING";
    public const string BolognaUnavailable = "BOLOGNA_UNAVAILABLE";
    public const string BolognaParseFailed = "BOLOGNA_PARSE_FAILED";
    public const string ImportInProgress = "IMPORT_IN_PROGRESS";
    public const string ImportAlreadyApplied = "IMPORT_ALREADY_APPLIED";
    public const string ImportDetailsPending = "IMPORT_DETAILS_PENDING";
    public const string NoNewerOutcomeSet = "NO_NEWER_OUTCOME_SET";
```

```csharp
// AuditActions.cs: add
    public const string BolognaImportApplied = "BolognaImportApplied";
    public const string OutcomeSetCreated = "OutcomeSetCreated";
    public const string OfferingOutcomeSetUpgraded = "OfferingOutcomeSetUpgraded";
    public const string CatalogCourseDeactivated = "CatalogCourseDeactivated";
```

- [ ] **Step 2: Add a 502 error type**
- Add `Upstream` to `ServiceErrorType`.
- In `ApiControllerBase.Failure`, add this switch arm before the default arm:

```csharp
            ServiceErrorType.Upstream => (StatusCodes.Status502BadGateway, "Dış servis hatası"),
```

- [ ] **Step 3: Add the permission (TDD)**

Add to `backend.tests/AccessRulesTests.cs`. Follow the file's existing helpers for building profiles; check them with `sed -n 1,40p backend.tests/AccessRulesTests.cs`. The test case is:

```csharp
    [Theory]
    [InlineData(TermStatus.Active, true)]
    [InlineData(TermStatus.Draft, false)]
    [InlineData(TermStatus.Closed, false)]
    public void Upgrade_outcome_set_is_responsible_head_or_faculty_and_active_only(TermStatus status, bool expected)
    {
        var responsible = new AccessProfile(1, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [5] = StaffRole.Responsible });
        var assistant = new AccessProfile(2, false, new HashSet<int>(), new Dictionary<int, StaffRole> { [5] = StaffRole.Assistant });
        var head = new AccessProfile(3, false, new HashSet<int> { 1 }, new Dictionary<int, StaffRole>());
        var target = new AccessTarget(DepartmentId: 1, OfferingId: 5, TermStatus: status);

        Assert.Equal(expected, AccessRules.IsAllowed(responsible, Permission.UpgradeOfferingOutcomeSet, target));
        Assert.Equal(expected, AccessRules.IsAllowed(head, Permission.UpgradeOfferingOutcomeSet, target));
        Assert.False(AccessRules.IsAllowed(assistant, Permission.UpgradeOfferingOutcomeSet, target));
    }
```

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter Upgrade_outcome_set`
Expected: compile error.

Then:
- Add `UpgradeOfferingOutcomeSet` to the `Permission` enum.
- Add this arm in `AccessRules.IsAllowed`, before `_ => false`:

```csharp
            Permission.UpgradeOfferingOutcomeSet =>
                (faculty || headOfTarget || staff == StaffRole.Responsible) && target.TermStatus == TermStatus.Active,
```

Re-run the test. Expected: 3 passed.

- [ ] **Step 4: Create the contracts**

```csharp
// backend/Contracts/BolognaContracts.cs
using System.ComponentModel.DataAnnotations;
using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Contracts;

public sealed record BolognaImportSummaryDto(
    int Id, int DepartmentId, ImportBatchStatus Status, DateTime StartedAt, string StartedByFullName,
    int TotalItems, int PendingDetails, int FailedDetails);

public sealed record FetchDetailsResultDto(int Fetched, int Failed, int Remaining, ImportBatchStatus Status);

public sealed record CourseFieldsDto(
    string CourseCode, string CourseName, int? Semester, decimal? Ects, CourseType? CourseType,
    int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog);

public sealed record BolognaImportItemDto(
    int Id, ImportChangeKind ChangeKind, ImportDetailStatus DetailStatus, ImportDecision Decision,
    bool IsBlocked, bool OutcomesChanged, string? Error, string? Warning,
    int? MatchedCourseId, CourseFieldsDto? Current, CourseFieldsDto Incoming,
    IReadOnlyList<string> CurrentOutcomes, IReadOnlyList<string> IncomingOutcomes, int? CurrentOutcomeVersionNo);

public sealed record BolognaImportDetailDto(BolognaImportSummaryDto Summary, IReadOnlyList<BolognaImportItemDto> Items);

public sealed class ItemDecisionRequest
{
    [Range(1, int.MaxValue)]
    public int ItemId { get; set; }

    public ImportDecision Decision { get; set; }
}

public sealed record ApplyImportResultDto(int Created, int Updated, int Deactivated, int Rejected, int OutcomeSetsCreated, int DraftOfferingsMoved);

public sealed record LearningOutcomeItemDto(int Id, string Code, int OrderNo, string Description);

public sealed record LearningOutcomeSetDto(
    int Id, int CourseId, int VersionNo, OutcomeSetSource Source, string? Note, DateTime CreatedAt,
    string? CreatedByFullName, IReadOnlyList<LearningOutcomeItemDto> Outcomes);

public sealed class OutcomeInput
{
    [MaxLength(20)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "Öğrenme çıktısı açıklaması zorunludur.")]
    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;
}

public sealed class CreateOutcomeSetRequest
{
    [MinLength(1, ErrorMessage = "En az bir öğrenme çıktısı girilmelidir.")]
    public List<OutcomeInput> Outcomes { get; set; } = [];

    [Required(ErrorMessage = "Sürüm notu zorunludur.")]
    [MaxLength(500)]
    public string Note { get; set; } = string.Empty;
}

public sealed record OfferingOutcomeSetDto(int OfferingId, int? OutcomeSetId, int? VersionNo, int? LatestVersionNo);
```

- [ ] **Step 5: Build**

Run: `dotnet build backend/SelcukSDS.Api.csproj 2>&1 | grep -c " error "`
Expected: only the errors left from Task 1 Step 4 (`ScoringService`), plus `Program.cs` until Tasks 7–8 exist.

---

### Task 7: `OutcomeSetService` (TDD)

**Files:**
- Create: `backend/Services/Bologna/OutcomeSetService.cs`, `backend.tests/OutcomeSetServiceTests.cs`

- [ ] **Step 1: Write the failing tests**

`OrgFixture` gives BIL301 offerings in the Active, Closed and Archived terms. The test adds a Draft term offering itself.

```csharp
// backend.tests/OutcomeSetServiceTests.cs
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class OutcomeSetServiceTests
{
    private static OutcomeSetService Service(OrgFixture f, int actorId) =>
        new(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    private static async Task<(int courseId, int draftOfferingId)> AddDraftOfferingAsync(OrgFixture f)
    {
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var draft = new AcademicTerm
        {
            FacultyId = f.FacultyId, AcademicYear = "2027-2028", Season = TermSeason.Fall, Status = TermStatus.Draft,
            StartDate = new DateOnly(2027, 9, 1), EndDate = new DateOnly(2028, 1, 31)
        };
        f.Db.AcademicTerms.Add(draft);
        await f.Db.SaveChangesAsync();
        var offering = new CourseOffering { CourseId = course.Id, TermId = draft.Id };
        f.Db.CourseOfferings.Add(offering);
        await f.Db.SaveChangesAsync();
        return (course.Id, offering.Id);
    }

    [Fact]
    public async Task New_version_moves_only_draft_offerings_and_keeps_old_rows()
    {
        var f = await OrgFixture.CreateAsync();
        var (courseId, draftId) = await AddDraftOfferingAsync(f);
        var service = Service(f, f.HeadBmId);
        var course = await f.Db.Courses.SingleAsync(c => c.Id == courseId);

        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Eski çıktı")], "ilk", null, default);
        await f.Db.SaveChangesAsync(); // v1.Id is assigned only after saving
        foreach (var o in f.Db.CourseOfferings.Where(o => o.CourseId == courseId)) o.LearningOutcomeSetId = v1.Id;
        await f.Db.SaveChangesAsync();

        var v2 = await service.CreateSetAsync(course, OutcomeSetSource.Bologna, [new("DÖÇ1", "Yeni çıktı"), new(null, "İkinci")], null, null, default);
        await f.Db.SaveChangesAsync();

        Assert.Equal(2, v2.VersionNo);
        Assert.Equal(["DÖÇ1", "DÖÇ2"], v2.Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Code));
        Assert.Equal(v2.Id, (await f.Db.CourseOfferings.FindAsync(draftId))!.LearningOutcomeSetId);
        foreach (var id in new[] { f.ActiveOfferingId, f.ClosedOfferingId, f.ArchivedOfferingId })
            Assert.Equal(v1.Id, (await f.Db.CourseOfferings.FindAsync(id))!.LearningOutcomeSetId);
        Assert.Equal("Eski çıktı", (await f.Db.LearningOutcomes.SingleAsync(o => o.LearningOutcomeSetId == v1.Id)).Description);
        Assert.Equal(2, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.OutcomeSetCreated));
    }

    [Fact]
    public async Task Upgrade_active_offering_clears_its_exam_mappings_and_is_audited()
    {
        var f = await OrgFixture.CreateAsync();
        var service = Service(f, f.ResponsibleId);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Eski")], "ilk", null, default);
        await f.Db.SaveChangesAsync();
        var offering = await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId);
        offering!.LearningOutcomeSetId = v1.Id;
        f.Db.ExamOutcomeMappings.Add(new ExamOutcomeMapping { ExamId = f.ActiveExamId, LearningOutcomeId = v1.Outcomes.First().Id, MappedQuestionNumbersJson = "[1,2]" });
        await f.Db.SaveChangesAsync();
        await service.CreateSetAsync(course, OutcomeSetSource.Bologna, [new(null, "Yeni")], null, null, default);
        await f.Db.SaveChangesAsync();

        var result = await service.UpgradeOfferingAsync(f.ActiveOfferingId, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.VersionNo);
        Assert.Empty(f.Db.ExamOutcomeMappings.Where(m => m.ExamId == f.ActiveExamId));
        var log = await f.Db.AuditLogs.SingleAsync(a => a.Action == AuditActions.OfferingOutcomeSetUpgraded);
        Assert.Contains("[1,2]", log.OldValuesJson);
    }

    [Fact]
    public async Task Upgrade_without_newer_version_is_conflict()
    {
        var f = await OrgFixture.CreateAsync();
        var service = Service(f, f.ResponsibleId);
        var course = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var v1 = await service.CreateSetAsync(course, OutcomeSetSource.Manual, [new(null, "Tek")], "ilk", null, default);
        await f.Db.SaveChangesAsync();
        (await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId))!.LearningOutcomeSetId = v1.Id;
        await f.Db.SaveChangesAsync();

        var result = await service.UpgradeOfferingAsync(f.ActiveOfferingId, default);
        Assert.Equal("NO_NEWER_OUTCOME_SET", result.Code);
    }
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter OutcomeSetServiceTests`
Expected: compile error, because `OutcomeSetService` is not defined.

- [ ] **Step 3: Implement**

```csharp
// backend/Services/Bologna/OutcomeSetService.cs
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Bologna;

public sealed record NewOutcome(string? Code, string Description);

public interface IOutcomeSetService
{
    /// <summary>Adds a new version (not saved), moves Draft-term offerings to it and records the audit row.</summary>
    Task<LearningOutcomeSet> CreateSetAsync(
        Course course, OutcomeSetSource source, IReadOnlyList<NewOutcome> outcomes, string? note, int? importBatchId, CancellationToken ct);

    /// <summary>Moves an Active-term offering to the latest version and clears its exam mappings. Saves.</summary>
    Task<ServiceResult<OfferingOutcomeSetDto>> UpgradeOfferingAsync(int offeringId, CancellationToken ct);
}

public sealed class OutcomeSetService(AppDbContext db, IAuditLogger audit, ICurrentUser currentUser) : IOutcomeSetService
{
    public async Task<LearningOutcomeSet> CreateSetAsync(
        Course course, OutcomeSetSource source, IReadOnlyList<NewOutcome> outcomes, string? note, int? importBatchId, CancellationToken ct)
    {
        var lastVersion = await db.LearningOutcomeSets.Where(s => s.CourseId == course.Id).MaxAsync(s => (int?)s.VersionNo, ct) ?? 0;
        // Sets added earlier in the same unit of work (not yet saved) also count.
        lastVersion = Math.Max(lastVersion, db.LearningOutcomeSets.Local.Where(s => s.CourseId == course.Id).Select(s => s.VersionNo).DefaultIfEmpty(0).Max());

        var set = new LearningOutcomeSet
        {
            Course = course,
            CourseId = course.Id,
            VersionNo = lastVersion + 1,
            Source = source,
            ImportBatchId = importBatchId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = DateTime.UtcNow,
            CreatedById = currentUser.UserId,
            Outcomes = outcomes.Select((o, i) => new LearningOutcome
            {
                OrderNo = i + 1,
                Code = string.IsNullOrWhiteSpace(o.Code) ? $"DÖÇ{i + 1}" : o.Code.Trim(),
                Description = o.Description.Trim()
            }).ToList()
        };
        db.LearningOutcomeSets.Add(set);

        var draftOfferings = await db.CourseOfferings
            .Where(o => o.CourseId == course.Id && o.Term.Status == TermStatus.Draft)
            .ToListAsync(ct);
        foreach (var offering in draftOfferings)
        {
            offering.LearningOutcomeSet = set;
        }

        audit.Record(AuditActions.OutcomeSetCreated, nameof(Course), course.Id,
            newValues: new { set.VersionNo, Source = source.ToString(), OutcomeCount = set.Outcomes.Count, MovedDraftOfferingIds = draftOfferings.Select(o => o.Id).ToList() },
            departmentId: course.DepartmentId);
        return set;
    }

    public async Task<ServiceResult<OfferingOutcomeSetDto>> UpgradeOfferingAsync(int offeringId, CancellationToken ct)
    {
        var offering = await db.CourseOfferings
            .Include(o => o.Course)
            .Include(o => o.LearningOutcomeSet)
            .FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return ServiceResult<OfferingOutcomeSetDto>.Fail(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        }

        var latest = await db.LearningOutcomeSets
            .Where(s => s.CourseId == offering.CourseId)
            .OrderByDescending(s => s.VersionNo)
            .FirstOrDefaultAsync(ct);
        if (latest is null || latest.Id == offering.LearningOutcomeSetId)
        {
            return ServiceResult<OfferingOutcomeSetDto>.Fail(ServiceErrorType.Conflict, "Daha yeni bir öğrenme çıktısı sürümü yok.", ErrorCodes.NoNewerOutcomeSet);
        }

        var examIds = await db.Exams.Where(e => e.OfferingId == offeringId).Select(e => e.Id).ToListAsync(ct);
        var mappings = await db.ExamOutcomeMappings.Where(m => examIds.Contains(m.ExamId)).ToListAsync(ct);
        var oldVersion = offering.LearningOutcomeSet?.VersionNo;

        audit.Record(AuditActions.OfferingOutcomeSetUpgraded, nameof(CourseOffering), offering.Id,
            oldValues: new
            {
                VersionNo = oldVersion,
                Mappings = mappings.Select(m => new { m.ExamId, m.LearningOutcomeId, m.MappedQuestionNumbersJson }).ToList()
            },
            newValues: new { latest.VersionNo },
            departmentId: offering.Course.DepartmentId);

        db.ExamOutcomeMappings.RemoveRange(mappings);
        offering.LearningOutcomeSetId = latest.Id;
        await db.SaveChangesAsync(ct);

        return ServiceResult<OfferingOutcomeSetDto>.Ok(new OfferingOutcomeSetDto(offering.Id, latest.Id, latest.VersionNo, latest.VersionNo));
    }
}
```

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter OutcomeSetServiceTests`
Expected: 3 passed. `ScoringService` compile errors may block this run. If they do, do Task 9 Steps 1–3 first, then come back.

---

### Task 8: `BolognaImportService` (TDD with a fake handler)

**Files:**
- Create: `backend/Services/Bologna/BolognaImportService.cs`, `backend.tests/BolognaImportServiceTests.cs`, `backend.tests/TestSupport/FakeBolognaClient.cs`

- [ ] **Step 1: Create the fake client**

```csharp
// backend.tests/TestSupport/FakeBolognaClient.cs
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests.TestSupport;

internal sealed class FakeBolognaClient : IBolognaClient
{
    public string? ListHtml { get; set; }
    public Dictionary<string, string> Details { get; } = new();
    public HashSet<string> FailingDetails { get; } = new();
    public bool ListUnavailable { get; set; }
    public int DetailCalls;

    public Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct) =>
        ListUnavailable ? throw new BolognaUnavailableException("down") : Task.FromResult(ListHtml ?? string.Empty);

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct)
    {
        Interlocked.Increment(ref DetailCalls);
        if (FailingDetails.Contains(bolognaCourseId)) throw new BolognaUnavailableException("detail down");
        return Task.FromResult(Details.GetValueOrDefault(bolognaCourseId, "<html></html>"));
    }

    /// <summary>Minimal list page in the real site's structure.</summary>
    public static string List(params (int semester, string code, string name, string id, int ects, bool compulsory)[] rows)
    {
        var html = new System.Text.StringBuilder();
        foreach (var group in rows.GroupBy(r => r.semester))
        {
            html.Append($"<table><thead><tr><th colspan=\"8\">D&#246;nem {group.Key}</th></tr></thead><tbody>");
            foreach (var r in group)
            {
                html.Append($"<tr><td><b>{r.code}</b></td><td><a onclick=\"sDgetir('{r.id}')\">{r.name}</a></td>" +
                            $"<td><b>{r.ects}</b></td><td><label>{(r.compulsory ? "Normal Ders (Zorunlu)" : "Seçmeli Ders")}</label></td><td>X</td></tr>");
            }
            html.Append("</tbody></table>");
        }
        return html.ToString();
    }

    public static string Detail(int theory, int practice, params string[] outcomes) =>
        $"<table><tbody><tr><td><span class=\"arrowed-right\">{theory} / {practice}</span></td></tr></tbody></table>" +
        "<table><thead><tr><th>DERS ÖĞRENİM ÇIKTILARI</th></tr></thead><tbody>" +
        string.Concat(outcomes.Select((o, i) => $"<tr><td>D.Ö.Ç.{i + 1}</td><td>{o}</td><td>İyi</td></tr>")) +
        "</tbody></table>";
}
```

- [ ] **Step 2: Write the failing tests**

```csharp
// backend.tests/BolognaImportServiceTests.cs
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class BolognaImportServiceTests
{
    private static BolognaImportService Service(OrgFixture f, FakeBolognaClient client, int actorId = 0)
    {
        var user = new FakeCurrentUser(actorId == 0 ? f.HeadBmId : actorId);
        var audit = new AuditLogger(f.Db, user);
        return new BolognaImportService(f.Db, client, audit, user, new OutcomeSetService(f.Db, audit, user));
    }

    private static async Task<FakeBolognaClient> SetupBmAsync(OrgFixture f)
    {
        var bm = await f.Db.Departments.FindAsync(f.BmId);
        bm!.BolognaProgramId = "bm-lisans";
        await f.Db.SaveChangesAsync();
        // Catalog: BIL301 (stays), plus 3301500 which Bologna no longer lists.
        f.Db.Courses.Add(new SelcukSDS.Api.Domain.Entities.Course { DepartmentId = f.BmId, CourseCode = "3301500", CourseName = "Eski Ders" });
        await f.Db.SaveChangesAsync();

        var client = new FakeBolognaClient
        {
            ListHtml = FakeBolognaClient.List(
                (3, "BIL301", "VERİ YAPILARI", "11", 5, true),
                (1, "3301151", "MATEMATİK-1", "12", 6, true))
        };
        client.Details["11"] = FakeBolognaClient.Detail(3, 1, "Ağaç yapılarını uygular", "Graf algoritmalarını uygular");
        client.Details["12"] = FakeBolognaClient.Detail(4, 0, "Limit bulur");
        return client;
    }

    [Fact]
    public async Task Start_requires_program_id_and_reports_unavailable_site()
    {
        var f = await OrgFixture.CreateAsync();
        var missing = await Service(f, new FakeBolognaClient()).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_PROGRAM_MISSING", missing.Code);

        (await f.Db.Departments.FindAsync(f.BmId))!.BolognaProgramId = "bm-lisans";
        await f.Db.SaveChangesAsync();
        var down = await Service(f, new FakeBolognaClient { ListUnavailable = true }).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_UNAVAILABLE", down.Code);

        var empty = await Service(f, new FakeBolognaClient { ListHtml = "<html>bakım</html>" }).StartAsync(f.BmId, default);
        Assert.Equal("BOLOGNA_PARSE_FAILED", empty.Code);
        Assert.Empty(f.Db.BolognaImportBatches);
    }

    [Fact]
    public async Task Full_flow_creates_versions_moves_nothing_locked_and_blocks_second_apply()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);

        var started = await service.StartAsync(f.BmId, default);
        Assert.True(started.IsSuccess);
        Assert.Equal(3, started.Value!.TotalItems); // 2 listed + 1 removed

        var second = await service.StartAsync(f.BmId, default);
        Assert.Equal("IMPORT_IN_PROGRESS", second.Code);

        var progress = await service.FetchDetailsAsync(started.Value.Id, 1, default);
        Assert.Equal((1, 0, 1), (progress.Value!.Fetched, progress.Value.Failed, progress.Value.Remaining));
        progress = await service.FetchDetailsAsync(started.Value.Id, 10, default);
        Assert.Equal(ImportBatchStatus.Ready, progress.Value!.Status);

        var detail = (await service.GetAsync(started.Value.Id, default)).Value!;
        var bil301 = detail.Items.Single(i => i.Incoming.CourseCode == "BIL301");
        Assert.Equal(ImportChangeKind.Changed, bil301.ChangeKind); // semester/ects/hours/outcomes are new
        Assert.True(bil301.OutcomesChanged);
        Assert.Equal(ImportChangeKind.New, detail.Items.Single(i => i.Incoming.CourseCode == "3301151").ChangeKind);
        Assert.Equal(ImportChangeKind.Removed, detail.Items.Single(i => i.Incoming.CourseCode == "3301500").ChangeKind);

        var decided = await service.DecideAsync(started.Value.Id,
            detail.Items.Select(i => new ItemDecisionRequest { ItemId = i.Id, Decision = ImportDecision.Approved }).ToList(), default);
        Assert.True(decided.IsSuccess);

        var applied = await service.ApplyAsync(started.Value.Id, default);
        Assert.True(applied.IsSuccess);
        Assert.Equal((1, 1, 1), (applied.Value!.Created, applied.Value.Updated, applied.Value.Deactivated));

        var course = await f.Db.Courses.Include(c => c.OutcomeSets).ThenInclude(s => s.Outcomes).SingleAsync(c => c.CourseCode == "BIL301");
        Assert.Equal(3, course.Semester);
        Assert.Equal(CourseType.Compulsory, course.CourseType);
        Assert.Equal(["Ağaç yapılarını uygular", "Graf algoritmalarını uygular"],
            course.OutcomeSets.Single().Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Description));
        // Active/Closed/Archived offerings were not pinned to the new set (they had none and stay unchanged).
        Assert.Null((await f.Db.CourseOfferings.FindAsync(f.ActiveOfferingId))!.LearningOutcomeSetId);
        Assert.False((await f.Db.Courses.SingleAsync(c => c.CourseCode == "3301500")).IsActiveInCatalog);
        Assert.NotNull((await f.Db.Departments.FindAsync(f.BmId))!.BolognaSyncedAt);
        Assert.Equal(1, await f.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.BolognaImportApplied));

        var again = await service.ApplyAsync(started.Value.Id, default);
        Assert.Equal("IMPORT_ALREADY_APPLIED", again.Code);
    }

    [Fact]
    public async Task Failed_detail_can_be_retried_and_empty_outcomes_never_overwrite_a_version()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        client.FailingDetails.Add("11");
        client.Details["12"] = "<html>çıktı tablosu yok</html>";
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var first = await service.FetchDetailsAsync(batchId, 10, default);
        Assert.Equal(1, first.Value!.Failed);
        Assert.Equal(ImportBatchStatus.Fetching, first.Value.Status);

        client.FailingDetails.Clear();
        var retry = await service.FetchDetailsAsync(batchId, 10, default);
        Assert.Equal(ImportBatchStatus.Ready, retry.Value!.Status);

        var math = (await service.GetAsync(batchId, default)).Value!.Items.Single(i => i.Incoming.CourseCode == "3301151");
        Assert.NotNull(math.Warning);
        Assert.Empty(math.IncomingOutcomes);
    }

    [Fact]
    public async Task Failed_details_can_be_skipped_and_the_rest_applies()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        client.FailingDetails.Add("11"); // BIL301 keeps failing
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;

        var early = await service.SkipFailedAsync(batchId, default);
        Assert.Equal("IMPORT_DETAILS_PENDING", early.Code); // 3301151 not fetched yet

        var fetched = await service.FetchDetailsAsync(batchId, 20, default);
        Assert.Equal(ImportBatchStatus.Fetching, fetched.Value!.Status);

        var skipped = await service.SkipFailedAsync(batchId, default);
        Assert.Equal(1, skipped.Value);

        var detail = (await service.GetAsync(batchId, default)).Value!;
        Assert.Equal(ImportBatchStatus.Ready, detail.Summary.Status);
        var bil301 = detail.Items.Single(i => i.Incoming.CourseCode == "BIL301");
        Assert.True(bil301.IsBlocked);
        Assert.Equal(ImportDecision.Rejected, bil301.Decision);
        Assert.NotNull(bil301.Warning);

        var approveSkipped = await service.DecideAsync(batchId,
            [new ItemDecisionRequest { ItemId = bil301.Id, Decision = ImportDecision.Approved }], default);
        Assert.False(approveSkipped.IsSuccess);

        var math = detail.Items.Single(i => i.Incoming.CourseCode == "3301151");
        await service.DecideAsync(batchId, [new ItemDecisionRequest { ItemId = math.Id, Decision = ImportDecision.Approved }], default);
        var applied = await service.ApplyAsync(batchId, default);
        Assert.Equal(1, applied.Value!.Created);
        var untouched = await f.Db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        Assert.Null(untouched.BolognaCourseId);

        var again = await service.SkipFailedAsync(batchId, default);
        Assert.Equal("IMPORT_ALREADY_APPLIED", again.Code);
    }

    [Fact]
    public async Task Pending_decisions_count_as_rejected()
    {
        var f = await OrgFixture.CreateAsync();
        var client = await SetupBmAsync(f);
        var service = Service(f, client);
        var batchId = (await service.StartAsync(f.BmId, default)).Value!.Id;
        await service.FetchDetailsAsync(batchId, 20, default);

        var applied = await service.ApplyAsync(batchId, default);

        Assert.Equal(3, applied.Value!.Rejected);
        Assert.True((await f.Db.Courses.SingleAsync(c => c.CourseCode == "3301500")).IsActiveInCatalog);
        Assert.False(await f.Db.Courses.AnyAsync(c => c.CourseCode == "3301151"));
    }
}
```

- [ ] **Step 3: Run the tests and verify they fail**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaImportServiceTests`
Expected: compile error, because `BolognaImportService` is not defined.

- [ ] **Step 4: Implement**

```csharp
// backend/Services/Bologna/BolognaImportService.cs
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services.Bologna;

public interface IBolognaImportService
{
    Task<ServiceResult<BolognaImportSummaryDto>> StartAsync(int departmentId, CancellationToken ct);
    Task<ServiceResult<FetchDetailsResultDto>> FetchDetailsAsync(int batchId, int take, CancellationToken ct);
    Task<ServiceResult<BolognaImportDetailDto>> GetAsync(int batchId, CancellationToken ct);
    Task<BolognaImportSummaryDto?> GetCurrentAsync(int departmentId, CancellationToken ct);
    Task<ServiceResult<int>> DecideAsync(int batchId, IReadOnlyList<ItemDecisionRequest> decisions, CancellationToken ct);
    Task<ServiceResult<ApplyImportResultDto>> ApplyAsync(int batchId, CancellationToken ct);
    Task<ServiceResult<int>> DiscardAsync(int batchId, CancellationToken ct);
    Task<ServiceResult<int>> SkipFailedAsync(int batchId, CancellationToken ct);
}

public sealed class BolognaImportService(
    AppDbContext db,
    IBolognaClient client,
    IAuditLogger audit,
    ICurrentUser currentUser,
    IOutcomeSetService outcomeSets) : IBolognaImportService
{
    private const int MaxParallelRequests = 4;
    private const string NoOutcomesWarning = "Bologna'da bu ders için öğrenme çıktısı yok; mevcut çıktılar korunur.";

    public async Task<ServiceResult<BolognaImportSummaryDto>> StartAsync(int departmentId, CancellationToken ct)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        if (department is null)
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.NotFound, "Bölüm bulunamadı.");
        if (string.IsNullOrWhiteSpace(department.BolognaProgramId))
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Validation, "Bölümün Bologna program kimliği tanımlı değil.", ErrorCodes.BolognaProgramMissing);

        var open = await OpenBatchQuery(departmentId).Select(b => b.Id).FirstOrDefaultAsync(ct);
        if (open != 0)
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Conflict, $"Bu bölüm için süren bir aktarım var (#{open}).", ErrorCodes.ImportInProgress);

        string html;
        try
        {
            html = await client.GetCourseListHtmlAsync(department.BolognaProgramId, ct);
        }
        catch (BolognaUnavailableException)
        {
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Upstream, "Bologna sitesine şu an ulaşılamıyor, mevcut veriler değişmedi.", ErrorCodes.BolognaUnavailable);
        }

        var listed = BolognaHtmlParser.ParseCourseList(html);
        if (listed.Count == 0)
            return Fail<BolognaImportSummaryDto>(ServiceErrorType.Upstream, "Bologna ders listesi okunamadı; site yapısı değişmiş olabilir.", ErrorCodes.BolognaParseFailed);

        var catalog = await db.Courses.AsNoTracking()
            .Where(c => c.DepartmentId == departmentId)
            .Select(c => new CatalogSnapshot(c.Id, c.CourseCode, c.CourseName, c.Semester, c.Ects, c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog))
            .ToListAsync(ct);
        var match = BolognaDiff.MatchList(listed, catalog);

        var batch = new BolognaImportBatch
        {
            DepartmentId = departmentId,
            ProgramId = department.BolognaProgramId,
            StartedById = currentUser.RequireUserId(),
            StartedAt = DateTime.UtcNow,
            Status = ImportBatchStatus.Fetching
        };
        foreach (var item in match.Items)
        {
            batch.Items.Add(new BolognaImportItem
            {
                CourseCode = item.Listed.Code,
                CourseName = item.Listed.Name,
                Semester = item.Listed.Semester,
                Ects = item.Listed.Ects,
                CourseType = item.Listed.CourseType,
                BolognaCourseId = item.Listed.BolognaCourseId,
                MatchedCourseId = item.Match?.CourseId,
                ChangeKind = item.Kind,
                IsBlocked = item.IsBlocked,
                Warning = item.Warning,
                DetailStatus = item.IsBlocked ? ImportDetailStatus.NotApplicable : ImportDetailStatus.Pending
            });
        }
        foreach (var removed in match.Removed)
        {
            batch.Items.Add(new BolognaImportItem
            {
                CourseCode = removed.CourseCode,
                CourseName = removed.CourseName,
                Semester = removed.Semester,
                Ects = removed.Ects,
                CourseType = removed.CourseType,
                MatchedCourseId = removed.CourseId,
                ChangeKind = ImportChangeKind.Removed,
                DetailStatus = ImportDetailStatus.NotApplicable
            });
        }

        if (batch.Items.All(i => i.DetailStatus != ImportDetailStatus.Pending)) batch.Status = ImportBatchStatus.Ready;
        db.BolognaImportBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return ServiceResult<BolognaImportSummaryDto>.Ok(await SummaryAsync(batch.Id, ct));
    }

    public async Task<ServiceResult<FetchDetailsResultDto>> FetchDetailsAsync(int batchId, int take, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<FetchDetailsResultDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Fetching && batch.Status != ImportBatchStatus.Ready)
            return Fail<FetchDetailsResultDto>(ServiceErrorType.Conflict, "Aktarım kapanmış.", ErrorCodes.ImportAlreadyApplied);

        take = Math.Clamp(take, 1, 20);
        var items = await db.BolognaImportItems
            .Where(i => i.BatchId == batchId && (i.DetailStatus == ImportDetailStatus.Pending || i.DetailStatus == ImportDetailStatus.Failed))
            .OrderBy(i => i.DetailStatus).ThenBy(i => i.Id)
            .Take(take)
            .ToListAsync(ct);

        // HTTP in parallel (max 4); DbContext work stays sequential.
        using var gate = new SemaphoreSlim(MaxParallelRequests);
        var fetches = items.Select(async item =>
        {
            await gate.WaitAsync(ct);
            try { return (item, html: await client.GetCourseDetailHtmlAsync(batch.ProgramId, item.BolognaCourseId!, ct), error: (string?)null); }
            catch (BolognaUnavailableException ex) { return (item, html: (string?)null, error: ex.Message); }
            finally { gate.Release(); }
        }).ToList();
        var results = await Task.WhenAll(fetches);

        var matchedIds = items.Where(i => i.MatchedCourseId is not null).Select(i => i.MatchedCourseId!.Value).ToList();
        var snapshots = await db.Courses.AsNoTracking().Where(c => matchedIds.Contains(c.Id))
            .Select(c => new CatalogSnapshot(c.Id, c.CourseCode, c.CourseName, c.Semester, c.Ects, c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog))
            .ToDictionaryAsync(c => c.CourseId, ct);
        var currentOutcomes = await LatestOutcomesAsync(matchedIds, ct);

        int fetched = 0, failed = 0;
        foreach (var (item, html, error) in results)
        {
            if (html is null)
            {
                item.DetailStatus = ImportDetailStatus.Failed;
                item.Error = error;
                failed++;
                continue;
            }

            var detail = BolognaHtmlParser.ParseCourseDetail(html);
            item.TheoryHours = detail.TheoryHours;
            item.PracticeHours = detail.PracticeHours;
            item.OutcomesJson = JsonSerializer.Serialize(detail.Outcomes);
            item.DetailStatus = ImportDetailStatus.Fetched;
            item.Error = null;
            item.Warning = detail.Outcomes.Count == 0 ? NoOutcomesWarning : null;

            var snapshot = item.MatchedCourseId is int id ? snapshots.GetValueOrDefault(id) : null;
            var existing = item.MatchedCourseId is int cid ? currentOutcomes.GetValueOrDefault(cid) ?? [] : [];
            item.OutcomesChanged = detail.Outcomes.Count > 0 && !BolognaDiff.SameOutcomes(existing, detail.Outcomes);
            var listed = new BolognaListedCourse(item.CourseCode, item.CourseName, item.Semester, item.Ects, item.CourseType, item.BolognaCourseId ?? string.Empty);
            item.ChangeKind = BolognaDiff.Classify(listed, snapshot, detail.TheoryHours, detail.PracticeHours, item.OutcomesChanged);
            fetched++;
        }

        await db.SaveChangesAsync(ct);
        var remaining = await db.BolognaImportItems.CountAsync(i => i.BatchId == batchId &&
            (i.DetailStatus == ImportDetailStatus.Pending || i.DetailStatus == ImportDetailStatus.Failed), ct);
        if (remaining == 0 && batch.Status == ImportBatchStatus.Fetching)
        {
            batch.Status = ImportBatchStatus.Ready;
            batch.ConcurrencyStamp = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }

        return ServiceResult<FetchDetailsResultDto>.Ok(new FetchDetailsResultDto(fetched, failed, remaining, batch.Status));
    }

    public async Task<ServiceResult<BolognaImportDetailDto>> GetAsync(int batchId, CancellationToken ct)
    {
        if (!await db.BolognaImportBatches.AnyAsync(b => b.Id == batchId, ct))
            return Fail<BolognaImportDetailDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");

        var items = await db.BolognaImportItems.AsNoTracking().Where(i => i.BatchId == batchId).OrderBy(i => i.Semester).ThenBy(i => i.CourseCode).ToListAsync(ct);
        var matchedIds = items.Where(i => i.MatchedCourseId is not null).Select(i => i.MatchedCourseId!.Value).ToList();
        var courses = await db.Courses.AsNoTracking().Where(c => matchedIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var outcomes = await LatestOutcomesAsync(matchedIds, ct);
        var versions = await db.LearningOutcomeSets.AsNoTracking().Where(s => matchedIds.Contains(s.CourseId))
            .GroupBy(s => s.CourseId).Select(g => new { g.Key, Max = g.Max(s => s.VersionNo) }).ToDictionaryAsync(x => x.Key, x => x.Max, ct);

        var dtos = items.Select(i =>
        {
            var course = i.MatchedCourseId is int id ? courses.GetValueOrDefault(id) : null;
            return new BolognaImportItemDto(
                i.Id, i.ChangeKind, i.DetailStatus, i.Decision, i.IsBlocked, i.OutcomesChanged, i.Error, i.Warning, i.MatchedCourseId,
                course is null ? null : new CourseFieldsDto(course.CourseCode, course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog),
                new CourseFieldsDto(i.CourseCode, i.CourseName, i.Semester, i.Ects, i.CourseType, i.TheoryHours, i.PracticeHours, i.ChangeKind != ImportChangeKind.Removed),
                course is null ? [] : outcomes.GetValueOrDefault(course.Id) ?? [],
                JsonSerializer.Deserialize<List<string>>(i.OutcomesJson) ?? [],
                course is null ? null : versions.TryGetValue(course.Id, out var v) ? v : null);
        }).ToList();

        return ServiceResult<BolognaImportDetailDto>.Ok(new BolognaImportDetailDto(await SummaryAsync(batchId, ct), dtos));
    }

    public async Task<BolognaImportSummaryDto?> GetCurrentAsync(int departmentId, CancellationToken ct)
    {
        var id = await OpenBatchQuery(departmentId).Select(b => b.Id).FirstOrDefaultAsync(ct);
        return id == 0 ? null : await SummaryAsync(id, ct);
    }

    public async Task<ServiceResult<int>> DecideAsync(int batchId, IReadOnlyList<ItemDecisionRequest> decisions, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Ready)
            return Fail<int>(ServiceErrorType.Conflict, "Karar yalnızca hazır aktarımda verilebilir.", ErrorCodes.ImportAlreadyApplied);

        var ids = decisions.Select(d => d.ItemId).ToList();
        var items = await db.BolognaImportItems.Where(i => i.BatchId == batchId && ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var decision in decisions)
        {
            if (!items.TryGetValue(decision.ItemId, out var item))
                return Fail<int>(ServiceErrorType.Validation, $"#{decision.ItemId} bu aktarıma ait değil.");
            if (decision.Decision == ImportDecision.Approved && item.IsBlocked)
                return Fail<int>(ServiceErrorType.Validation, $"{item.CourseCode} yinelenen kod nedeniyle onaylanamaz.");
            item.Decision = decision.Decision;
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<int>.Ok(decisions.Count);
    }

    public async Task<ServiceResult<ApplyImportResultDto>> ApplyAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<ApplyImportResultDto>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Ready)
            return Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, "Bu aktarım zaten uygulanmış ya da kapatılmış.", ErrorCodes.ImportAlreadyApplied);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        int created = 0, updated = 0, deactivated = 0, rejected = 0, setsCreated = 0, moved = 0;

        foreach (var item in batch.Items)
        {
            if (item.Decision != ImportDecision.Approved || item.ChangeKind == ImportChangeKind.Unchanged)
            {
                if (item.Decision != ImportDecision.Approved) { item.Decision = ImportDecision.Rejected; rejected++; }
                continue;
            }

            var outcomes = JsonSerializer.Deserialize<List<string>>(item.OutcomesJson) ?? [];
            switch (item.ChangeKind)
            {
                case ImportChangeKind.New:
                {
                    var course = new Course { DepartmentId = batch.DepartmentId };
                    CopyFields(item, course);
                    db.Courses.Add(course);
                    await db.SaveChangesAsync(ct);
                    audit.Record(AuditActions.CatalogCourseCreated, nameof(Course), course.Id,
                        newValues: new { course.CourseCode, course.CourseName, course.Semester, course.Ects, Source = "Bologna" }, departmentId: course.DepartmentId);
                    created++;
                    if (outcomes.Count > 0)
                    {
                        await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Bologna, outcomes.Select(o => new NewOutcome(null, o)).ToList(), null, batch.Id, ct);
                        setsCreated++;
                    }
                    break;
                }
                case ImportChangeKind.Changed:
                {
                    var course = await db.Courses.FirstAsync(c => c.Id == item.MatchedCourseId, ct);
                    var old = new { course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog };
                    CopyFields(item, course);
                    audit.Record(AuditActions.CatalogCourseUpdated, nameof(Course), course.Id, oldValues: old,
                        newValues: new { course.CourseName, course.Semester, course.Ects, course.CourseType, course.TheoryHours, course.PracticeHours, course.IsActiveInCatalog },
                        departmentId: course.DepartmentId);
                    updated++;
                    if (item.OutcomesChanged && outcomes.Count > 0)
                    {
                        var before = await db.CourseOfferings.CountAsync(o => o.CourseId == course.Id && o.Term.Status == TermStatus.Draft, ct);
                        await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Bologna, outcomes.Select(o => new NewOutcome(null, o)).ToList(), null, batch.Id, ct);
                        setsCreated++;
                        moved += before;
                    }
                    break;
                }
                case ImportChangeKind.Removed:
                {
                    var course = await db.Courses.FirstAsync(c => c.Id == item.MatchedCourseId, ct);
                    course.IsActiveInCatalog = false;
                    audit.Record(AuditActions.CatalogCourseDeactivated, nameof(Course), course.Id,
                        oldValues: new { IsActiveInCatalog = true }, newValues: new { IsActiveInCatalog = false }, departmentId: course.DepartmentId);
                    deactivated++;
                    break;
                }
            }
        }

        batch.Status = ImportBatchStatus.Applied;
        batch.AppliedAt = DateTime.UtcNow;
        batch.AppliedById = currentUser.RequireUserId();
        batch.ConcurrencyStamp = Guid.NewGuid();
        var department = await db.Departments.FirstAsync(d => d.Id == batch.DepartmentId, ct);
        department.BolognaSyncedAt = batch.AppliedAt;
        var result = new ApplyImportResultDto(created, updated, deactivated, rejected, setsCreated, moved);
        audit.Record(AuditActions.BolognaImportApplied, nameof(BolognaImportBatch), batch.Id, newValues: result, departmentId: batch.DepartmentId);

        try
        {
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail<ApplyImportResultDto>(ServiceErrorType.Conflict, "Bu aktarım başka bir kullanıcı tarafından uygulandı.", ErrorCodes.ImportAlreadyApplied);
        }

        return ServiceResult<ApplyImportResultDto>.Ok(result);
    }

    public async Task<ServiceResult<int>> DiscardAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status is ImportBatchStatus.Applied or ImportBatchStatus.Discarded)
            return Fail<int>(ServiceErrorType.Conflict, "Bu aktarım zaten kapatılmış.", ErrorCodes.ImportAlreadyApplied);
        batch.Status = ImportBatchStatus.Discarded;
        batch.ConcurrencyStamp = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ServiceResult<int>.Ok(batch.Id);
    }

    /// <summary>
    /// Excludes rows whose detail page could not be fetched so the batch can become Ready (user decision).
    /// The excluded courses are left untouched; the next import picks them up again.
    /// </summary>
    public async Task<ServiceResult<int>> SkipFailedAsync(int batchId, CancellationToken ct)
    {
        var batch = await db.BolognaImportBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return Fail<int>(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        if (batch.Status != ImportBatchStatus.Fetching)
            return Fail<int>(ServiceErrorType.Conflict, "Aktarım ayrıntı getirme aşamasında değil.", ErrorCodes.ImportAlreadyApplied);
        if (batch.Items.Any(i => i.DetailStatus == ImportDetailStatus.Pending))
            return Fail<int>(ServiceErrorType.Conflict, "Henüz getirilmemiş dersler var; önce getirmeyi tamamlayın.", ErrorCodes.ImportDetailsPending);

        var failed = batch.Items.Where(i => i.DetailStatus == ImportDetailStatus.Failed).ToList();
        foreach (var item in failed)
        {
            item.Warning = $"Ayrıntı alınamadı ({item.Error}); bu aktarımda dışarıda bırakıldı.";
            item.Error = null;
            item.DetailStatus = ImportDetailStatus.NotApplicable;
            item.IsBlocked = true;
            item.Decision = ImportDecision.Rejected;
        }

        batch.Status = ImportBatchStatus.Ready;
        batch.ConcurrencyStamp = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ServiceResult<int>.Ok(failed.Count);
    }

    private static void CopyFields(BolognaImportItem item, Course course)
    {
        course.CourseCode = item.CourseCode;
        course.CourseName = item.CourseName;
        course.Semester = item.Semester;
        course.Ects = item.Ects;
        course.CourseType = item.CourseType;
        course.TheoryHours = item.TheoryHours;
        course.PracticeHours = item.PracticeHours;
        course.BolognaCourseId = item.BolognaCourseId;
        course.IsActiveInCatalog = true;
    }

    private IQueryable<BolognaImportBatch> OpenBatchQuery(int departmentId) =>
        db.BolognaImportBatches.Where(b => b.DepartmentId == departmentId &&
            (b.Status == ImportBatchStatus.Fetching || b.Status == ImportBatchStatus.Ready));

    private async Task<Dictionary<int, IReadOnlyList<string>>> LatestOutcomesAsync(IReadOnlyCollection<int> courseIds, CancellationToken ct)
    {
        var sets = await db.LearningOutcomeSets.AsNoTracking()
            .Where(s => courseIds.Contains(s.CourseId))
            .Select(s => new { s.CourseId, s.VersionNo, Outcomes = s.Outcomes.OrderBy(o => o.OrderNo).Select(o => o.Description).ToList() })
            .ToListAsync(ct);
        return sets.GroupBy(s => s.CourseId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.OrderByDescending(s => s.VersionNo).First().Outcomes);
    }

    private async Task<BolognaImportSummaryDto> SummaryAsync(int batchId, CancellationToken ct) =>
        await db.BolognaImportBatches.AsNoTracking().Where(b => b.Id == batchId)
            .Select(b => new BolognaImportSummaryDto(
                b.Id, b.DepartmentId, b.Status, b.StartedAt,
                db.Users.Where(u => u.Id == b.StartedById).Select(u => u.FullName).FirstOrDefault() ?? string.Empty,
                b.Items.Count,
                b.Items.Count(i => i.DetailStatus == ImportDetailStatus.Pending),
                b.Items.Count(i => i.DetailStatus == ImportDetailStatus.Failed)))
            .FirstAsync(ct);

    private static ServiceResult<T> Fail<T>(ServiceErrorType type, string message, string? code = null) =>
        ServiceResult<T>.Fail(type, message, code);
}
```

Note on `moved`: `CreateSetAsync` moves Draft offerings, so the Draft count taken before the call is the number moved. In the test fixture there are no Draft offerings, so `DraftOfferingsMoved` is 0.

- [ ] **Step 5: Run the tests and verify they pass**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj --filter BolognaImportServiceTests`
Expected: 5 passed.

---

### Task 9: `ScoringService` — outcomes from the pinned set, mappings per exam

**Files:**
- Modify: `backend/Contracts/ExamContracts.cs:258-285`, `backend/Services/ScoringService.cs` (`GetLearningOutcomesAsync` ~697, `CompleteExamAsync` ~740-778, `GetExamAnalysisAsync` ~853, `BuildExamAnalysis` ~1407 and ~1719)
- Modify: `backend.tests/ExamScoringAndMatchingTests.cs:190-205`, `backend.tests/ComprehensiveSdsTests.cs:302`

- [ ] **Step 1: Change the contracts**

Replace `CompleteExamRequest`, `LearningOutcomeInput` and `LearningOutcomeDto` with:

```csharp
public sealed class CompleteExamRequest
{
    /// <summary>Açık uçlu sınavlarda soru sayısı bu adımda güncellenebilir (1..200).</summary>
    [Range(1, 200)]
    public int? QuestionCount { get; set; }

    /// <summary>Soru eşlemeleri; çıktılar açılışın bağlı olduğu sürümden gelir ve burada değiştirilemez.</summary>
    public List<OutcomeMappingInput>? OutcomeMappings { get; set; }

    /// <summary>Eski biçim (çıktı metni gönderme). Doluysa istek 400 ile reddedilir.</summary>
    public System.Text.Json.JsonElement? LearningOutcomes { get; set; }
}

public sealed class OutcomeMappingInput
{
    [Range(1, int.MaxValue)]
    public int LearningOutcomeId { get; set; }

    /// <summary>Bu çıktıyı ölçen soru numaraları (1..QuestionCount).</summary>
    public List<int> MappedQuestionNumbers { get; set; } = [];
}

public sealed record LearningOutcomeDto(
    int Id,
    string Code,
    int OrderNo,
    string Description,
    IReadOnlyList<int> MappedQuestionNumbers);

/// <summary>Analysis input: an outcome of the pinned set with this exam's mapping.</summary>
public sealed record OutcomeWithMapping(int Id, string Description, IReadOnlyList<int> MappedQuestionNumbers);
```

- [ ] **Step 2: Add a private loader to `ScoringService` and use it in `GetLearningOutcomesAsync`**

```csharp
    private async Task<List<LearningOutcomeDto>> LoadOutcomesAsync(int examId, int? outcomeSetId, CancellationToken ct)
    {
        if (outcomeSetId is null) return [];
        var outcomes = await db.LearningOutcomes.AsNoTracking()
            .Where(o => o.LearningOutcomeSetId == outcomeSetId)
            .OrderBy(o => o.OrderNo)
            .ToListAsync(ct);
        var mappings = await db.ExamOutcomeMappings.AsNoTracking()
            .Where(m => m.ExamId == examId)
            .ToDictionaryAsync(m => m.LearningOutcomeId, m => m.MappedQuestionNumbersJson, ct);
        return outcomes.Select(o => new LearningOutcomeDto(
            o.Id, o.Code, o.OrderNo, o.Description,
            mappings.TryGetValue(o.Id, out var json) ? DeserializeQuestionNumbers(json) : [])).ToList();
    }
```

Replace the body of `GetLearningOutcomesAsync` after the not-found check with:

```csharp
        return ServiceResult<IReadOnlyList<LearningOutcomeDto>>.Ok(
            await LoadOutcomesAsync(examId, exam.Offering.LearningOutcomeSetId, ct));
```

- [ ] **Step 3: Replace the `if (request.LearningOutcomes is not null) { ... }` block in `CompleteExamAsync` (lines ~740–778)**

```csharp
        if (request.LearningOutcomes is { ValueKind: not System.Text.Json.JsonValueKind.Null })
        {
            return ServiceResult<ExamSummaryDto>.Fail(
                ServiceErrorType.Validation,
                "Öğrenme çıktısı metinleri sınavda değiştirilemez; yalnızca soru eşlemesi gönderilebilir.");
        }

        if (request.OutcomeMappings is not null)
        {
            var allowedIds = exam.Offering.LearningOutcomeSetId is int setId
                ? await db.LearningOutcomes.Where(o => o.LearningOutcomeSetId == setId).Select(o => o.Id).ToListAsync(ct)
                : [];

            foreach (var mapping in request.OutcomeMappings)
            {
                if (!allowedIds.Contains(mapping.LearningOutcomeId))
                {
                    return ServiceResult<ExamSummaryDto>.Fail(ServiceErrorType.Validation,
                        "Öğrenme çıktısı bu ders açılışının çıktı sürümüne ait değil.");
                }

                var invalidQuestions = mapping.MappedQuestionNumbers.Where(q => q < 1 || q > exam.QuestionCount).ToList();
                if (invalidQuestions.Count > 0)
                {
                    return ServiceResult<ExamSummaryDto>.Fail(
                        ServiceErrorType.Validation,
                        $"Öğrenme çıktısı için geçersiz soru numaraları ({string.Join(", ", invalidQuestions)}). Soru numaraları 1..{exam.QuestionCount} aralığında olmalıdır.");
                }
            }

            db.ExamOutcomeMappings.RemoveRange(await db.ExamOutcomeMappings.Where(m => m.ExamId == examId).ToListAsync(ct));
            db.ExamOutcomeMappings.AddRange(request.OutcomeMappings.Select(m => new ExamOutcomeMapping
            {
                ExamId = examId,
                LearningOutcomeId = m.LearningOutcomeId,
                MappedQuestionNumbersJson = JsonSerializer.Serialize(m.MappedQuestionNumbers.Distinct().OrderBy(x => x).ToList(), JsonOptions)
            }));
        }
```

Check that the `exam` query in `CompleteExamAsync` includes `Offering`: run `sed -n 722,732p backend/Services/ScoringService.cs`. If it does not, add `.Include(e => e.Offering)`.

- [ ] **Step 4: Analysis input**
- In `GetExamAnalysisAsync` (~853), replace the `learningOutcomes` query with:

```csharp
        var learningOutcomes = (await LoadOutcomesAsync(exam.Id, exam.Offering.LearningOutcomeSetId, ct))
            .Select(o => new OutcomeWithMapping(o.Id, o.Description, o.MappedQuestionNumbers))
            .ToList();
```

- In the `BuildExamAnalysis` signature (~1412), change `IReadOnlyList<LearningOutcome> learningOutcomes` to `IReadOnlyList<OutcomeWithMapping> learningOutcomes`.
- In the outcome loop (~1721), replace `DeserializeQuestionNumbers(lo.MappedQuestionNumbersJson)` with `lo.MappedQuestionNumbers`.
- Run `grep -n "LearningOutcomes\b\|LearningOutcome\b" backend/Services/ScoringService.cs` and fix any remaining references the same way, including the Excel export around line 1174, which only reads `report.LearningOutcomes` (a DTO, unaffected).

- [ ] **Step 5: Update the existing tests**

In `ExamScoringAndMatchingTests.cs`, replace the `CompleteExamAsync(... LearningOutcomes = [...] ...)` call (lines ~190–205) with:

```csharp
        var outcomeSet = new LearningOutcomeSet
        {
            CourseId = course.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes =
            [
                new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Temel veri yapılarını ve karmaşıklık analizini kavrar." },
                new LearningOutcome { OrderNo = 2, Code = "DÖÇ2", Description = "Ağaç ve graf algoritmalarını uygular." }
            ]
        };
        _db.LearningOutcomeSets.Add(outcomeSet);
        await _db.SaveChangesAsync();
        offering.LearningOutcomeSetId = outcomeSet.Id;
        await _db.SaveChangesAsync();
        var ordered = outcomeSet.Outcomes.OrderBy(o => o.OrderNo).ToList();

        var completeResult = await _scoringService.CompleteExamAsync(exam.Id, new CompleteExamRequest
        {
            OutcomeMappings =
            [
                new OutcomeMappingInput { LearningOutcomeId = ordered[0].Id, MappedQuestionNumbers = [1, 2, 3] },
                new OutcomeMappingInput { LearningOutcomeId = ordered[1].Id, MappedQuestionNumbers = [4, 5] }
            ]
        });
```

Add `using SelcukSDS.Api.Domain;` and `using SelcukSDS.Api.Domain.Entities;` if they are missing.

In `ComprehensiveSdsTests.cs:302`, the last empty collection argument stays `[]`. Its type now infers as `OutcomeWithMapping`, so no change is needed unless the compiler asks for one.

- [ ] **Step 6: Add a regression test: mappings are per exam and texts are immutable**

Append to `ExamScoringAndMatchingTests.cs`:

```csharp
    [Fact]
    public async Task Outcome_mappings_are_per_exam_and_texts_cannot_be_sent()
    {
        var hasher = new PasswordHasher();
        await DbSeeder.SeedAsync(_db, hasher, NullLogger.Instance, new SeedOptions { Demo = true, DemoPassword = "DemoPass2026!" });
        var course = await _db.Courses.SingleAsync(c => c.CourseCode == "BIL301");
        var offering = await _db.CourseOfferings.SingleAsync(o => o.CourseId == course.Id);
        var set = new LearningOutcomeSet
        {
            CourseId = course.Id, VersionNo = 1, Source = OutcomeSetSource.Manual, CreatedAt = DateTime.UtcNow,
            Outcomes = [new LearningOutcome { OrderNo = 1, Code = "DÖÇ1", Description = "Çıktı" }]
        };
        _db.LearningOutcomeSets.Add(set);
        await _db.SaveChangesAsync();
        offering.LearningOutcomeSetId = set.Id;
        var examA = new Exam { OfferingId = offering.Id, ExamType = ExamType.Midterm, QuestionCount = 5 };
        var examB = new Exam { OfferingId = offering.Id, ExamType = ExamType.Final, QuestionCount = 5 };
        _db.Exams.AddRange(examA, examB);
        await _db.SaveChangesAsync();
        var outcomeId = set.Outcomes.Single().Id;

        Assert.True((await _scoringService.CompleteExamAsync(examA.Id, new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [1, 2] }] })).IsSuccess);
        Assert.True((await _scoringService.CompleteExamAsync(examB.Id, new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = outcomeId, MappedQuestionNumbers = [5] }] })).IsSuccess);

        Assert.Equal([1, 2], (await _scoringService.GetLearningOutcomesAsync(examA.Id)).Value!.Single().MappedQuestionNumbers);
        Assert.Equal([5], (await _scoringService.GetLearningOutcomesAsync(examB.Id)).Value!.Single().MappedQuestionNumbers);

        var legacy = await _scoringService.CompleteExamAsync(examA.Id, new CompleteExamRequest
            { LearningOutcomes = System.Text.Json.JsonDocument.Parse("[{\"description\":\"x\"}]").RootElement });
        Assert.False(legacy.IsSuccess);
        Assert.Equal(ServiceErrorType.Validation, legacy.ErrorType);

        var foreign = await _scoringService.CompleteExamAsync(examA.Id, new CompleteExamRequest
            { OutcomeMappings = [new OutcomeMappingInput { LearningOutcomeId = 999999, MappedQuestionNumbers = [1] }] });
        Assert.False(foreign.IsSuccess);
    }
```

Check that the demo seed creates exactly one BIL301 offering. The existing test at line 65 already relies on `SingleAsync`. Confirm the hasher type name with `sed -n 55,63p backend.tests/ExamScoringAndMatchingTests.cs` and use the same type.

- [ ] **Step 7: Run the whole backend suite**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj`
Expected: all green (the 240 existing tests, minus or plus the edited ones, plus the new ones).

---

### Task 10: Controllers

**Files:**
- Create: `backend/Controllers/BolognaImportsController.cs`
- Modify: `backend/Controllers/CatalogCoursesController.cs`, `backend/Controllers/OfferingsController.cs`, `backend/Controllers/DepartmentsController.cs`, `backend/Contracts/OrganizationContracts.cs`
- Test: `backend.tests/BolognaControllersTests.cs`

- [ ] **Step 1: Extend the DTOs in `OrganizationContracts.cs`**

```csharp
public sealed record DepartmentDto(int Id, string Code, string Name, bool IsActive, int? HeadUserId, string? HeadFullName,
    string? BolognaProgramId, DateTime? BolognaSyncedAt);

public sealed record CatalogCourseDto(
    int Id, int DepartmentId, string DepartmentName, string CourseCode, string CourseName,
    int? Semester, int? Credit, decimal? Ects, int OfferingCount,
    CourseType? CourseType, int? TheoryHours, int? PracticeHours, bool IsActiveInCatalog,
    int? LatestOutcomeVersionNo, OutcomeSetSource? LatestOutcomeSource);

public sealed record OfferingDto(
    int Id, int CourseId, string CourseCode, string CourseName, int DepartmentId, string DepartmentName,
    int TermId, string AcademicYear, TermSeason Season, TermStatus TermStatus,
    IReadOnlyList<StaffMemberDto> Staff, int ExamCount,
    int? OutcomeSetId, int? OutcomeSetVersionNo, int? LatestOutcomeSetVersionNo);
```

Add to `SaveDepartmentRequest`:

```csharp
    [MaxLength(200)]
    [RegularExpression(@"^[a-z0-9_\-]+$", ErrorMessage = "Bologna program kimliği yalnızca küçük harf, rakam, '_' ve '-' içerebilir.")]
    public string? BolognaProgramId { get; set; }
```

Then update the three `Project` methods to fill the new constructor arguments:
- `DepartmentsController.Project`: `d.BolognaProgramId, d.BolognaSyncedAt`.
- `CatalogCoursesController.Project`:

```csharp
            c.CourseType, c.TheoryHours, c.PracticeHours, c.IsActiveInCatalog,
            c.OutcomeSets.Max(s => (int?)s.VersionNo),
            c.OutcomeSets.OrderByDescending(s => s.VersionNo).Select(s => (OutcomeSetSource?)s.Source).FirstOrDefault())
```

- `OfferingsController.Project`:

```csharp
            o.LearningOutcomeSetId,
            o.LearningOutcomeSet != null ? o.LearningOutcomeSet.VersionNo : null,
            o.Course.OutcomeSets.Max(s => (int?)s.VersionNo))
```

- `DepartmentsController.Update`:
  - Add `department.BolognaProgramId = string.IsNullOrWhiteSpace(request.BolognaProgramId) ? null : request.BolognaProgramId.Trim();`.
  - Include `BolognaProgramId` in the old/new values of the audit record.
- `OfferingsController.Create` (line ~69): pin the latest set when the offering is opened:

```csharp
        var latestSetId = await db.LearningOutcomeSets.Where(s => s.CourseId == course.Id)
            .OrderByDescending(s => s.VersionNo).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct);
        var offering = new CourseOffering { CourseId = course.Id, TermId = term.Id, LearningOutcomeSetId = latestSetId };
```

- [ ] **Step 2: Create `BolognaImportsController`**

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Api.Controllers;

/// <summary>Bologna department import (spec 2 §7). Head of the department or faculty management.</summary>
public sealed class BolognaImportsController(
    AppDbContext db, IAccessScopeService access, IBolognaImportService imports) : ApiControllerBase
{
    [HttpPost("api/departments/{departmentId:int}/bologna-imports")]
    public async Task<ActionResult<BolognaImportSummaryDto>> Start(int departmentId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct) is { } denied) return denied;
        var result = await imports.StartAsync(departmentId, ct);
        if (result.Code == ErrorCodes.ImportInProgress)
        {
            var current = await imports.GetCurrentAsync(departmentId, ct);
            var conflict = Failure(ServiceErrorType.Conflict, result.Error!, result.Code);
            if (conflict is ObjectResult { Value: ProblemDetails problem }) problem.Extensions["batchId"] = current?.Id;
            return conflict;
        }
        return FromResult(result);
    }

    [HttpGet("api/departments/{departmentId:int}/bologna-imports/current")]
    public async Task<ActionResult<BolognaImportSummaryDto?>> Current(int departmentId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct) is { } denied) return denied;
        return Ok(await imports.GetCurrentAsync(departmentId, ct));
    }

    [HttpPost("api/bologna-imports/{id:int}/fetch-details")]
    public async Task<ActionResult<FetchDetailsResultDto>> FetchDetails(int id, [FromQuery] int take = 10, CancellationToken ct = default) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.FetchDetailsAsync(id, take, ct));

    [HttpGet("api/bologna-imports/{id:int}")]
    public async Task<ActionResult<BolognaImportDetailDto>> Get(int id, CancellationToken ct) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.GetAsync(id, ct));

    [HttpPatch("api/bologna-imports/{id:int}/items")]
    public async Task<ActionResult<int>> Decide(int id, [FromBody] List<ItemDecisionRequest> decisions, CancellationToken ct) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.DecideAsync(id, decisions, ct));

    [HttpPost("api/bologna-imports/{id:int}/apply")]
    public async Task<ActionResult<ApplyImportResultDto>> Apply(int id, CancellationToken ct) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.ApplyAsync(id, ct));

    [HttpPost("api/bologna-imports/{id:int}/discard")]
    public async Task<ActionResult<int>> Discard(int id, CancellationToken ct) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.DiscardAsync(id, ct));

    [HttpPost("api/bologna-imports/{id:int}/skip-failed")]
    public async Task<ActionResult<int>> SkipFailed(int id, CancellationToken ct) =>
        await GuardAsync(id, ct) ?? FromResult(await imports.SkipFailedAsync(id, ct));

    private async Task<ActionResult?> GuardAsync(int batchId, CancellationToken ct)
    {
        var departmentId = await db.BolognaImportBatches.Where(b => b.Id == batchId).Select(b => (int?)b.DepartmentId).FirstOrDefaultAsync(ct);
        if (departmentId is null) return Failure(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        return await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct);
    }
}
```

The `ActionResult?` → `ActionResult<T>` coalescing compiles because `ActionResult<T>` has an implicit conversion from `ActionResult`. If the compiler rejects the `??` mix, rewrite each action as `if (await GuardAsync(id, ct) is { } denied) return denied; return FromResult(...);`.

- [ ] **Step 3: Add outcome-set endpoints to `CatalogCoursesController`**

Add the constructor parameter `IOutcomeSetService outcomeSets` and these actions:

```csharp
    [HttpGet("{id:int}/outcome-sets")]
    public async Task<ActionResult<IReadOnlyList<LearningOutcomeSetDto>>> OutcomeSets(int id, CancellationToken ct)
    {
        if (!await db.Courses.AnyAsync(c => c.Id == id, ct)) return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        var sets = await db.LearningOutcomeSets.AsNoTracking()
            .Where(s => s.CourseId == id)
            .OrderByDescending(s => s.VersionNo)
            .Select(s => new LearningOutcomeSetDto(
                s.Id, s.CourseId, s.VersionNo, s.Source, s.Note, s.CreatedAt,
                db.Users.Where(u => u.Id == s.CreatedById).Select(u => u.FullName).FirstOrDefault(),
                s.Outcomes.OrderBy(o => o.OrderNo).Select(o => new LearningOutcomeItemDto(o.Id, o.Code, o.OrderNo, o.Description)).ToList()))
            .ToListAsync(ct);
        return Ok(sets);
    }

    [HttpPost("{id:int}/outcome-sets")]
    public async Task<ActionResult<LearningOutcomeSetDto>> CreateOutcomeSet(int id, [FromBody] CreateOutcomeSetRequest request, CancellationToken ct)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (course is null) return Failure(ServiceErrorType.NotFound, "Ders bulunamadı.");
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: course.DepartmentId), ct) is { } denied) return denied;
        if (request.Outcomes.Any(o => string.IsNullOrWhiteSpace(o.Description)))
            return Failure(ServiceErrorType.Validation, "Öğrenme çıktısı açıklaması boş olamaz.");

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var set = await outcomeSets.CreateSetAsync(course, OutcomeSetSource.Manual,
            request.Outcomes.Select(o => new NewOutcome(o.Code, o.Description)).ToList(), request.Note, null, ct);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Ok(new LearningOutcomeSetDto(set.Id, set.CourseId, set.VersionNo, set.Source, set.Note, set.CreatedAt, null,
            set.Outcomes.OrderBy(o => o.OrderNo).Select(o => new LearningOutcomeItemDto(o.Id, o.Code, o.OrderNo, o.Description)).ToList()));
    }
```

Add `using SelcukSDS.Api.Domain;` and `using SelcukSDS.Api.Services.Bologna;`.

- [ ] **Step 4: Add the upgrade endpoint to `OfferingsController`**

Add the constructor parameter `IOutcomeSetService outcomeSets`. Then:

```csharp
    [HttpPost("{offeringId:int}/outcome-set/upgrade")]
    public async Task<ActionResult<OfferingOutcomeSetDto>> UpgradeOutcomeSet(int offeringId, CancellationToken ct)
    {
        var context = await access.GetOfferingContextAsync(offeringId, ct);
        if (context is null) return Failure(ServiceErrorType.NotFound, "Ders açılışı bulunamadı.");
        if (await EnsureAsync(access, Permission.UpgradeOfferingOutcomeSet,
                new AccessTarget(context.DepartmentId, offeringId, context.TermStatus), ct) is { } denied) return denied;
        return FromResult(await outcomeSets.UpgradeOfferingAsync(offeringId, ct));
    }
```

Check the property names of `OfferingContext` with `grep -n "record OfferingContext" -A3 backend/Services/Access/AccessScopeService.cs` and adapt `DepartmentId` / `TermStatus` if they differ.

- [ ] **Step 5: Update every test that constructs these controllers**

Run `grep -rn "new CatalogCoursesController\|new OfferingsController" backend.tests`. For each hit, add the new argument:

```csharp
new OutcomeSetService(f.Db, new AuditLogger(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId))
```

- [ ] **Step 6: Write the controller authorization tests**

```csharp
// backend.tests/BolognaControllersTests.cs
using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public class BolognaControllersTests
{
    private static BolognaImportsController Imports(OrgFixture f, int actorId, FakeBolognaClient client)
    {
        var user = new FakeCurrentUser(actorId);
        var audit = new AuditLogger(f.Db, user);
        return new BolognaImportsController(f.Db, new AccessScopeService(f.Db, user),
            new BolognaImportService(f.Db, client, audit, user, new OutcomeSetService(f.Db, audit, user)));
    }

    [Fact]
    public async Task Other_department_head_gets_403_and_own_head_reaches_the_service()
    {
        var f = await OrgFixture.CreateAsync();
        var client = new FakeBolognaClient { ListUnavailable = true };

        var foreign = await Imports(f, f.HeadEemId, client).Start(f.BmId, default);
        Assert.Equal(403, Assert.IsType<ObjectResult>(foreign.Result).StatusCode);

        var own = await Imports(f, f.HeadBmId, client).Start(f.BmId, default);
        Assert.Equal(400, Assert.IsType<ObjectResult>(own.Result).StatusCode); // BOLOGNA_PROGRAM_MISSING
    }

    [Fact]
    public async Task Upgrade_is_forbidden_for_assistant_and_term_locked_when_closed()
    {
        var f = await OrgFixture.CreateAsync();
        OfferingsController Offerings(int actorId) =>
            UsersAndOfferingsControllersTests.CreateOfferingsController(f, actorId);

        var assistant = await Offerings(f.AssistantId).UpgradeOutcomeSet(f.ActiveOfferingId, default);
        Assert.Equal(403, Assert.IsType<ObjectResult>(assistant.Result).StatusCode);

        var closed = await Offerings(f.ResponsibleId).UpgradeOutcomeSet(f.ClosedOfferingId, default);
        Assert.Equal(409, Assert.IsType<ObjectResult>(closed.Result).StatusCode);
    }
}
```

In `UsersAndOfferingsControllersTests.cs`, expose the existing private `OfferingsController` factory (line ~27) as `internal static OfferingsController CreateOfferingsController(OrgFixture f, int actorId)` and keep using it there. If that factory is shaped differently, adapt the call while keeping the same constructor arguments.

- [ ] **Step 7: Run all backend tests**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj`
Expected: all green.

---

### Task 11: Migration and verification on PostgreSQL

**Files:**
- Create: `backend/Data/Migrations/<timestamp>_BolognaImportV2.cs` (generated, then hand-edited)

- [ ] **Step 1: Generate**

Run: `cd backend && dotnet ef migrations add BolognaImportV2 --output-dir Data/Migrations`
Expected: a new migration file. Its `Up` drops `LearningOutcomes.CourseId` and `MappedQuestionNumbersJson` and adds `LearningOutcomeSetId`.

- [ ] **Step 2: Hand-edit `Up` so no data is lost**

Reorder the generated operations in `Up` into these phases:
1. Create the tables `LearningOutcomeSets`, `ExamOutcomeMappings`, `BolognaImportBatches`, `BolognaImportItems`.
2. Add the new columns to `Courses`, `Departments` and `CourseOfferings`.
3. Add `LearningOutcomes.LearningOutcomeSetId` as **nullable** (change the generated `nullable: false` to `true` for this step), plus `Code` (default `""`) and `OrderNo` (default `0`).
4. Insert this SQL block:

```csharp
            migrationBuilder.Sql("""
                INSERT INTO "LearningOutcomeSets" ("CourseId", "VersionNo", "Source", "Note", "CreatedAt")
                SELECT DISTINCT "CourseId", 1, 'Manual', 'Geçiş öncesi veri', now()
                FROM "LearningOutcomes";

                UPDATE "LearningOutcomes" lo
                SET "LearningOutcomeSetId" = s."Id"
                FROM "LearningOutcomeSets" s
                WHERE s."CourseId" = lo."CourseId";

                UPDATE "LearningOutcomes" lo
                SET "OrderNo" = r.rn, "Code" = 'DÖÇ' || r.rn
                FROM (SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "CourseId" ORDER BY "Id") AS rn FROM "LearningOutcomes") r
                WHERE r."Id" = lo."Id";

                INSERT INTO "ExamOutcomeMappings" ("ExamId", "LearningOutcomeId", "MappedQuestionNumbersJson")
                SELECT e."Id", lo."Id", lo."MappedQuestionNumbersJson"
                FROM "LearningOutcomes" lo
                JOIN "CourseOfferings" o ON o."CourseId" = lo."CourseId"
                JOIN "Exams" e ON e."OfferingId" = o."Id";

                UPDATE "CourseOfferings" o
                SET "LearningOutcomeSetId" = s."Id"
                FROM "LearningOutcomeSets" s
                WHERE s."CourseId" = o."CourseId";
                """);
```

5. After the SQL:
   - `AlterColumn` `LearningOutcomeSetId` to `nullable: false`.
   - Drop the FK and index on `LearningOutcomes.CourseId`, then drop `CourseId` and `MappedQuestionNumbersJson`.
   - Create the new indexes and FKs (the generated statements).

`Down` may stay as generated. It is lossy by nature, which is acceptable for a dev rollback.

- [ ] **Step 3: Seed outcome data and apply the migration to Postgres**

```bash
docker compose up -d postgres
# The current dev DB has no outcomes yet; add a synthetic one so the data path is really exercised:
docker compose exec -T postgres psql -U postgres -d selcuk_sds -c "INSERT INTO \"LearningOutcomes\" (\"CourseId\",\"Description\",\"MappedQuestionNumbersJson\") SELECT \"Id\", 'Sentetik çıktı', '[1,2]' FROM \"Courses\" WHERE \"CourseCode\"='BIL301';"
cd backend && dotnet ef database update
```

Check the DB name and user in `docker-compose.yml` / `appsettings.Development.json` first.
Expected: the migration applies without errors.

- [ ] **Step 4: Verify the data migration**

```bash
docker compose exec -T postgres psql -U postgres -d selcuk_sds -c "SELECT s.\"VersionNo\", s.\"Source\", lo.\"Code\", lo.\"Description\" FROM \"LearningOutcomeSets\" s JOIN \"LearningOutcomes\" lo ON lo.\"LearningOutcomeSetId\"=s.\"Id\";" \
  -c "SELECT COUNT(*) FROM \"CourseOfferings\" WHERE \"LearningOutcomeSetId\" IS NOT NULL;" \
  -c "SELECT \"ExamId\", \"MappedQuestionNumbersJson\" FROM \"ExamOutcomeMappings\";"
```

Expected:
- One v1/Manual set with `DÖÇ1 | Sentetik çıktı`.
- BIL301 offerings pinned.
- One mapping row per BIL301 exam with `[1, 2]`.

Also check the filtered unique index: insert two `Fetching` batches for the same department in a transaction, expect a unique violation, then roll back.

- [ ] **Step 5: Run the full backend suite again**

Run: `dotnet test backend.tests/SelcukSDS.Tests.csproj`
Expected: all green.

---

### Task 12: Live smoke test against bologna.selcuk.edu.tr (manual, no code)

- [ ] **Step 1:** Start the API (`cd backend && dotnet run`). Set the BM program id as Dekanlık:

```bash
TOKEN=$(curl -s localhost:5000/api/auth/login -H "Content-Type: application/json" -d '{"email":"dekanlik@selcuk.edu.tr","password":"<Seed__DemoPassword>"}' | python -c "import sys,json;print(json.load(sys.stdin)['token'])")
curl -s -X PUT localhost:5000/api/departments/1 -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"code":"BM","name":"Bilgisayar Mühendisliği","isActive":true,"bolognaProgramId":"teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans"}'
```

Check the login response field name and BM's department id (`GET /api/departments`) before running.

- [ ] **Step 2:** Start the import, call `fetch-details?take=20` until `remaining` is 0, then `GET` the batch.
Expected:
- About 118 listed items, plus Removed items for seed courses that are not on Bologna (for example `BIL301`/`BIL202`, whose codes are not Bologna codes).
- `3301151` has 6 outcomes.

Then discard the batch (`POST .../discard`) so the dev DB stays clean. Stop the API.

---

## Self-review notes

- **Spec coverage:**
  - §5 → Tasks 1–2, 11; §6 → Tasks 3–5, 7–8; §7 → Task 10.
  - §8 → Task 8 (`ApplyAsync`); §9 → Tasks 6–8.
  - §11 → Tasks 5, 8; §12 (backend) → Tasks 3–4, 6–11.
  - §10 (screens) → plan 2B.
- **Exam completion `LearningOutcomes` legacy field:** typed as `JsonElement?` so that old clients get a clear `400` instead of a silently ignored field.
