using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Reports;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Reports of yönerge §5 in three formats from one model: format=json (printable page → PDF), docx, xlsx.
/// Exam/offering routes are guarded by ScopeAuthorizationFilter ({examId}/{offeringId}); department and
/// faculty reports check the institutional role explicitly.
/// </summary>
[Route("api/reports")]
public sealed class ReportsController(IReportService reports, IAccessScopeService access) : ApiControllerBase
{
    [HttpGet("exams/{examId:int}")]
    [RequiresSubmittedReport]
    public async Task<IActionResult> Exam(int examId, [FromQuery] string? format, [FromQuery] bool showIdentities, CancellationToken ct) =>
        Render(await reports.ExamReportAsync(examId, showIdentities, ct), format);

    [HttpGet("offerings/{offeringId:int}/term")]
    [RequiresSubmittedReport(termReport: true)]
    public async Task<IActionResult> Term(int offeringId, [FromQuery] string? format, CancellationToken ct) =>
        Render(await reports.TermReportAsync(offeringId, ct), format);

    [HttpGet("departments/{departmentId:int}")]
    public async Task<IActionResult> Department(int departmentId, [FromQuery] int termId, [FromQuery] string? format, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ViewAuditLog, new AccessTarget(DepartmentId: departmentId), ct) is { } denied)
        {
            return denied;
        }

        return Render(await reports.DepartmentReportAsync(departmentId, termId, ct), format);
    }

    [HttpGet("faculty")]
    public async Task<IActionResult> Faculty([FromQuery] int termId, [FromQuery] string? format, CancellationToken ct)
    {
        if (await EnsureAsync(access, Permission.ManageFacultySettings, new AccessTarget(), ct) is { } denied)
        {
            return denied;
        }

        return Render(await reports.FacultyReportAsync(termId, ct), format);
    }

    private IActionResult Render(ServiceResult<ReportDocument> result, string? format)
    {
        if (!result.IsSuccess)
        {
            return Failure(result.ErrorType!.Value, result.Error!, result.Code);
        }

        var report = result.Value!;
        return format?.ToLowerInvariant() switch
        {
            "docx" => File(DocxWriter.Write(report),
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document", $"{report.FileBaseName}.docx"),
            "xlsx" => File(reports.ToExcel(report),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{report.FileBaseName}.xlsx"),
            _ => Ok(report)
        };
    }
}
