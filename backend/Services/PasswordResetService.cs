using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Audit;

namespace SelcukSDS.Api.Services;

public interface IPasswordResetService
{
    /// <param name="departmentIds">null: bölüm filtresi yok; aksi hâlde kadro bölümü bu listede olan kullanıcıların talepleri.</param>
    /// <param name="facultyQueue">
    /// null: hepsi; true: Dekanlık kuyruğu (<see cref="UserAccounts.ResetHandledByFaculty"/>: kurumsal rol sahipleri ve kadro
    /// bölümü olmayanlar); false: bölüm başkanı kuyruğu (geri kalanlar).
    /// </param>
    Task<IReadOnlyList<PasswordResetRequestDto>> ListAsync(
        PasswordResetStatus? status, IReadOnlyCollection<int>? departmentIds, CancellationToken ct = default, bool? facultyQueue = null);

    /// <summary>Talebi onaylar; rastgele geçici şifre üretir (yalnızca bu yanıtta bir kez döner).</summary>
    Task<ServiceResult<PasswordResetApprovalResponse>> ApproveAsync(int requestId, int processedByUserId, CancellationToken ct = default);

    Task<ServiceResult<PasswordResetRequestDto>> RejectAsync(int requestId, int processedByUserId, CancellationToken ct = default);
}

public sealed class PasswordResetService(
    AppDbContext db,
    ITemporaryPasswordService temporaryPasswords,
    IAuditLogger audit,
    ILogger<PasswordResetService> logger) : IPasswordResetService
{
    public async Task<IReadOnlyList<PasswordResetRequestDto>> ListAsync(
        PasswordResetStatus? status, IReadOnlyCollection<int>? departmentIds, CancellationToken ct = default, bool? facultyQueue = null)
    {
        var query = db.PasswordResetRequests.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(r => r.Status == status);
        }

        if (departmentIds is not null)
        {
            var ids = departmentIds.ToList();
            query = query.Where(r => r.User.HomeDepartmentId != null && ids.Contains(r.User.HomeDepartmentId.Value));
        }

        if (facultyQueue is bool wanted)
        {
            var facultyUserIds = db.Users.Where(UserAccounts.ResetHandledByFaculty).Select(u => u.Id);
            query = wanted
                ? query.Where(r => facultyUserIds.Contains(r.UserId))
                : query.Where(r => !facultyUserIds.Contains(r.UserId));
        }

        return await Project(query.OrderByDescending(r => r.RequestDate)).ToListAsync(ct);
    }

    public async Task<ServiceResult<PasswordResetApprovalResponse>> ApproveAsync(int requestId, int processedByUserId, CancellationToken ct = default)
    {
        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
        {
            return ServiceResult<PasswordResetApprovalResponse>.Fail(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        if (request.Status != PasswordResetStatus.Pending)
        {
            return ServiceResult<PasswordResetApprovalResponse>.Fail(ServiceErrorType.Conflict,
                $"Bu talep zaten işlenmiş (durum: {request.Status}).");
        }

        var temporaryPassword = temporaryPasswords.IssueTo(request.User, DateTime.UtcNow);
        MarkProcessed(request, PasswordResetStatus.Approved, processedByUserId);
        audit.Record(AuditActions.PasswordResetIssued, nameof(User), request.UserId,
            newValues: new { RequestId = request.Id }, departmentId: request.User.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Şifre sıfırlama talebi {RequestId} kullanıcı {AdminId} tarafından onaylandı.", requestId, processedByUserId);

        var dto = await Project(db.PasswordResetRequests.AsNoTracking().Where(r => r.Id == requestId)).FirstAsync(ct);
        return ServiceResult<PasswordResetApprovalResponse>.Ok(
            new PasswordResetApprovalResponse(dto, temporaryPassword, request.User.TempPasswordExpiresAt!.Value));
    }

    public async Task<ServiceResult<PasswordResetRequestDto>> RejectAsync(int requestId, int processedByUserId, CancellationToken ct = default)
    {
        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
        {
            return ServiceResult<PasswordResetRequestDto>.Fail(ServiceErrorType.NotFound, "Şifre sıfırlama talebi bulunamadı.");
        }

        if (request.Status != PasswordResetStatus.Pending)
        {
            return ServiceResult<PasswordResetRequestDto>.Fail(ServiceErrorType.Conflict,
                $"Bu talep zaten işlenmiş (durum: {request.Status}).");
        }

        MarkProcessed(request, PasswordResetStatus.Rejected, processedByUserId);
        audit.Record(AuditActions.PasswordResetRejected, nameof(User), request.UserId,
            newValues: new { RequestId = request.Id }, departmentId: request.User.HomeDepartmentId);
        await db.SaveChangesAsync(ct);

        var dto = await Project(db.PasswordResetRequests.AsNoTracking().Where(r => r.Id == requestId)).FirstAsync(ct);
        return ServiceResult<PasswordResetRequestDto>.Ok(dto);
    }

    private static void MarkProcessed(PasswordResetRequest request, PasswordResetStatus status, int processedByUserId)
    {
        request.Status = status;
        request.ProcessedByUserId = processedByUserId;
        request.ProcessedAt = DateTime.UtcNow;
    }

    private static IQueryable<PasswordResetRequestDto> Project(IQueryable<PasswordResetRequest> query) =>
        query.Select(r => new PasswordResetRequestDto(
            r.Id,
            r.UserId,
            r.User.FullName,
            r.User.Email,
            r.User.PersonnelId,
            r.User.HomeDepartmentId,
            r.RequestDate,
            r.Status,
            r.ProcessedByUserId,
            r.ProcessedByUser != null ? r.ProcessedByUser.FullName : null,
            r.ProcessedAt));
}
