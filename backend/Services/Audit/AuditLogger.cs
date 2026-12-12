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
        int? departmentId = null,
        int? offeringId = null);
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
        int? departmentId = null,
        int? offeringId = null)
    {
        var id = Convert.ToString(entityId, CultureInfo.InvariantCulture) ?? string.Empty;
        offeringId ??= ResolveOffering(entityType, id);
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = DateTime.UtcNow,
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = id,
            DepartmentId = departmentId,
            OfferingId = offeringId,
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues, Json),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues, Json),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        });
    }

    /// <summary>Links the row to its course offering so course filters and instructor scopes work (madde 8).</summary>
    private int? ResolveOffering(string entityType, string entityId)
    {
        if (!int.TryParse(entityId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        try
        {
            return entityType switch
            {
                nameof(CourseOffering) => id,
                nameof(Exam) => db.Exams.Find(id)?.OfferingId,
                nameof(CourseReport) => db.CourseReports.Find(id)?.OfferingId,
                nameof(OfferingStaff) => db.OfferingStaff.Find(id)?.OfferingId,
                nameof(AssessmentComponent) => db.AssessmentComponents.Find(id) is { } c
                    ? db.AssessmentPlans.Find(c.PlanId)?.OfferingId
                    : null,
                _ => null
            };
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
