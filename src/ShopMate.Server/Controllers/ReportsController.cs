using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using ShopMate.Business.Auth;
using ShopMate.Business.Reports;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize(Roles = UserRoles.Shopkeeper)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class ReportsController(ReportService reportService) : ControllerBase
{
    /// <summary>
    /// Credit sales and payments received in the period (by SaleDate / PaymentDate, both inclusive), plus the
    /// current total outstanding and overdue amounts. Defaults: from = first day of the current month, to = today.
    /// Shopkeeper only.
    /// </summary>
    [HttpGet("summary")]
    [ProducesResponseType<ReportSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Summary([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        return Ok(await reportService.GetSummaryAsync(from, to, cancellationToken));
    }

    /// <summary>
    /// The summary plus the four detailed reports (sales and payments in the period; current outstanding balances and
    /// overdue sales) with their totals: exactly the data contained in the PDF and Excel exports. Shopkeeper only.
    /// </summary>
    [HttpGet("details")]
    [ProducesResponseType<ReportBundle>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Details([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        return Ok(await reportService.GetDetailedAsync(from, to, cancellationToken));
    }

    /// <summary>
    /// Downloads a report as PDF or Excel. Shopkeeper only.
    /// </summary>
    /// <param name="format">pdf or xlsx.</param>
    /// <param name="report">all (default: summary and all reports), sales, payments, outstanding or overdue.</param>
    /// <param name="from">First day (inclusive) for sales and payments; default: first day of the current month.</param>
    /// <param name="to">Last day (inclusive); default: today.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="200">The file (application/pdf or the Excel OOXML content type), as an attachment.</response>
    /// <response code="400">Invalid format, report or date range.</response>
    [HttpGet("export")]
    // FileResult is documented by Swashbuckle as a binary body (type string, format binary).
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK, "application/pdf", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Export(
        [FromQuery, BindRequired] ReportFormat format,
        [FromQuery] ReportKind report = ReportKind.All,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        ReportFile file = await reportService.ExportAsync(report, format, from, to, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
