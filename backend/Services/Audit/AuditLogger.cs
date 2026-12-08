using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Audit;

public interface IAuditLogger
{
    /// <summary>
    /// Adds an audit row to the current DbContext. It is persisted by the caller's next SaveChanges,
    /// so it commits or fails together with the business change.
    /// </summary>
    void Record(
        string action,
        string entityType,
        object entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? departmentId = null);
}

public sealed class AuditLogger(AppDbContext db, ICurrentUser currentUser) : IAuditLogger
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        // Keep Turkish characters readable in audit rows; HTML-sensitive characters are still escaped.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public void Record(
        string action,
        string entityType,
        object entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? departmentId = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = DateTime.UtcNow,
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = Convert.ToString(entityId, CultureInfo.InvariantCulture) ?? string.Empty,
            DepartmentId = departmentId,
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues, Json),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues, Json),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        });
    }
}
