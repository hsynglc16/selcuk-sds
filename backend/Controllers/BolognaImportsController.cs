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
    /// <summary>Upper bound for one decision request (a department has far fewer courses).</summary>
    public const int MaxDecisionsPerRequest = 500;

    [HttpPost("api/departments/{departmentId:int}/bologna-imports")]
    public async Task<ActionResult<BolognaImportSummaryDto>> Start(int departmentId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct) is { } denied)
        {
            return denied;
        }

        var result = await imports.StartAsync(departmentId, ct);
        var response = FromResult(result);
        if (result.Code == ErrorCodes.ImportInProgress && response.Result is ObjectResult { Value: ProblemDetails problem })
        {
            // Lets the client jump to the batch that is already running.
            problem.Extensions["batchId"] = (await imports.GetCurrentAsync(departmentId, ct))?.Id;
        }

        return response;
    }

    [HttpGet("api/departments/{departmentId:int}/bologna-imports/current")]
    public async Task<ActionResult<BolognaImportSummaryDto?>> Current(int departmentId, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct) is { } denied)
        {
            return denied;
        }

        return Ok(await imports.GetCurrentAsync(departmentId, ct));
    }

    [HttpPost("api/bologna-imports/{id:int}/fetch-details")]
    public async Task<ActionResult<FetchDetailsResultDto>> FetchDetails(int id, [FromQuery] int take = 10, CancellationToken ct = default)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        return FromResult(await imports.FetchDetailsAsync(id, take, ct));
    }

    [HttpGet("api/bologna-imports/{id:int}")]
    public async Task<ActionResult<BolognaImportDetailDto>> Get(int id, CancellationToken ct)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        return FromResult(await imports.GetAsync(id, ct));
    }

    [HttpPatch("api/bologna-imports/{id:int}/items")]
    public async Task<ActionResult<int>> Decide(int id, [FromBody] List<ItemDecisionRequest> decisions, CancellationToken ct)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        if (decisions is null || decisions.Count > MaxDecisionsPerRequest || decisions.Any(d => d is null))
        {
            return Failure(ServiceErrorType.Validation, $"Karar listesi geçersiz: boş kayıt olmamalı ve en fazla {MaxDecisionsPerRequest} karar içermeli.");
        }

        return FromResult(await imports.DecideAsync(id, decisions, ct));
    }

    [HttpPost("api/bologna-imports/{id:int}/apply")]
    public async Task<ActionResult<ApplyImportResultDto>> Apply(int id, CancellationToken ct)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        return FromResult(await imports.ApplyAsync(id, ct));
    }

    [HttpPost("api/bologna-imports/{id:int}/discard")]
    public async Task<ActionResult<int>> Discard(int id, CancellationToken ct)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        return FromResult(await imports.DiscardAsync(id, ct));
    }

    /// <summary>Excludes the rows whose detail page keeps failing so the batch can become Ready.</summary>
    [HttpPost("api/bologna-imports/{id:int}/skip-failed")]
    public async Task<ActionResult<int>> SkipFailed(int id, CancellationToken ct)
    {
        if (await GuardAsync(id, ct) is { } denied) return denied;
        return FromResult(await imports.SkipFailedAsync(id, ct));
    }

    /// <summary>404 for an unknown batch; otherwise the department-level ManageCatalogCourses check.</summary>
    private async Task<ActionResult?> GuardAsync(int batchId, CancellationToken ct)
    {
        var departmentId = await db.BolognaImportBatches
            .Where(b => b.Id == batchId)
            .Select(b => (int?)b.DepartmentId)
            .FirstOrDefaultAsync(ct);
        if (departmentId is null)
        {
            return Failure(ServiceErrorType.NotFound, "Aktarım bulunamadı.");
        }

        return await EnsureAsync(access, Permission.ManageCatalogCourses, new AccessTarget(DepartmentId: departmentId), ct);
    }
}
