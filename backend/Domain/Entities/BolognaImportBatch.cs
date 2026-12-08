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
