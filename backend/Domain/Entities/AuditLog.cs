namespace SelcukSDS.Api.Domain.Entities;

/// <summary>Yalnızca eklenir; güncellenmez ve silinmez.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public int? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;

    /// <summary>Bölüm başkanının kendi bölüm kayıtlarını filtreleyebilmesi için.</summary>
    public int? DepartmentId { get; set; }

    /// <summary>İlgili ders açılışı (sınav, rapor, değerlendirme planı ve ders ataması işlemlerinde dolu).</summary>
    public int? OfferingId { get; set; }

    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public string? Reason { get; set; }
}
