using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Business.Sales;
using ShopMate.Business.Time;
using ShopMate.Server.Contracts;
using ShopMate.Server.Contracts.Sales;
using ShopMate.Server.Extensions;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/sales")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class SalesController(
    CreditSaleService saleService, SaleCorrectionService correctionService, CustomerService customerService, ShopClock clock) : ControllerBase
{

    /// <summary>
    /// Records a credit sale. Shopkeeper and Staff. The backend takes the current prices from the database,
    /// calculates line and sale totals, checks customer status, product status and available credit, and sets
    /// DueDate = SaleDate + 7 days. An Idempotency-Key header (for example a new UUID per sale) is required and makes
    /// retries safe: repeating the same request with the same key returns the original sale
    /// (header Idempotent-Replayed: true) instead of recording another one.
    /// </summary>
    /// <param name="request">Customer and items.</param>
    /// <param name="idempotencyKey">Required. Unique per sale (for example a UUID); 1 to 100 characters: letters, digits, '.', '_', ':' or '-'.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="201">The sale was recorded (or, for a repeated key, the original sale is returned).</response>
    /// <response code="400">Missing or invalid Idempotency-Key, or validation failed (blocked/inactive customer, inactive product, invalid quantity, credit limit exceeded, ...).</response>
    /// <response code="404">The customer does not exist.</response>
    /// <response code="409">A concurrent sale or payment for the same customer was saved first (nothing was recorded, retry),
    /// or the Idempotency-Key was already used for a different request.</response>
    [HttpPost]
    [Authorize(Roles = RoleSets.ShopkeeperOrStaff)]
    [ProducesResponseType<RecordedSaleResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        CreateSaleRequest request,
        [FromHeader(Name = IdempotencyHeaders.Key), Required] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        List<SaleLine> lines = request.Items!.Select(i => new SaleLine(i.ProductId!.Value, i.Quantity!.Value)).ToList();
        Caller caller = User.GetCaller();

        SaleRecordingResult result = await saleService.RecordAsync(
            request.CustomerId!.Value, lines, caller, idempotencyKey, cancellationToken);
        CreditSale sale = result.Sale;
        if (result.Replayed)
        {
            Response.Headers[IdempotencyHeaders.Replayed] = "true";
        }

        Customer customer = await customerService.GetAsync(sale.CustomerId, caller, cancellationToken);

        RecordedSaleResponse response = new(
            sale.Id, sale.CustomerId, sale.SaleDate, sale.DueDate, sale.TotalAmount, sale.Status,
            sale.Items.Select(SaleItemResponse.From).ToList(),
            customer.OutstandingBalance, customer.AvailableCredit);
        return CreatedAtAction(nameof(GetById), new { saleId = sale.Id }, response);
    }

    /// <summary>
    /// Corrects a recorded sale (Shopkeeper only). The listed items replace the sale's items; existing lines keep their
    /// historical name, unit and price unless a unitPrice is given explicitly, and a newly added product uses its current
    /// catalogue price unless overridden. A reason is required. The customer's outstanding balance changes by the
    /// difference; the sale date, due date and customer never change. Complete before/after snapshots are kept.
    /// </summary>
    /// <response code="200">The sale was corrected.</response>
    /// <response code="400">Invalid items or quantities, missing reason, no change, total below the amount already paid,
    /// or an increase for a blocked/inactive customer or beyond the available credit.</response>
    /// <response code="404">The sale does not exist.</response>
    /// <response code="409">The sale is fully paid (reverse its payment first), it was corrected since it was loaded
    /// (expectedCorrectionCount differs), or a concurrent sale/payment/reversal for the customer was saved first.</response>
    [HttpPost("{saleId:int}/corrections")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<SaleCorrectionResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Correct(int saleId, CorrectSaleRequest request, CancellationToken cancellationToken)
    {
        List<CorrectionLine> lines = request.Items!
            .Select(i => new CorrectionLine(i.ProductId!.Value, i.Quantity!.Value, i.UnitPrice))
            .ToList();
        SaleCorrectionResult result = await correctionService.CorrectAsync(
            saleId, request.ExpectedCorrectionCount!.Value, request.Reason, lines, User.GetCaller(), cancellationToken);

        // Re-read with allocations (and their payments) for the response.
        CreditSale sale = await saleService.GetAsync(saleId, User.GetCaller(), cancellationToken);
        return Ok(new SaleCorrectionResultResponse(
            result.Correction.Id,
            result.Correction.PreviousTotal,
            result.Correction.NewTotal,
            result.OutstandingAfter,
            result.AvailableCreditAfter,
            SaleDetailResponse.From(sale, clock.Today),
            "Sale corrected successfully"));
    }

    /// <summary>The sale's correction history, oldest first, with complete item snapshots before and after. Shopkeeper only.</summary>
    /// <response code="404">The sale does not exist.</response>
    [HttpGet("{saleId:int}/corrections")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<IReadOnlyList<SaleCorrectionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListCorrections(int saleId, CancellationToken cancellationToken)
    {
        IReadOnlyList<SaleCorrectionEntry> entries = await correctionService.ListAsync(saleId, cancellationToken);
        return Ok(entries.Select(SaleCorrectionResponse.From).ToList());
    }

    /// <summary>
    /// A sale with its items, amounts, due state and payment allocations.
    /// Shopkeeper and Staff can read any sale; a Customer can read only their own sales.
    /// </summary>
    [HttpGet("{saleId:int}")]
    [Authorize(Roles = RoleSets.ShopkeeperStaffOrCustomer)]
    [ProducesResponseType<SaleDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int saleId, CancellationToken cancellationToken)
    {
        CreditSale sale = await saleService.GetAsync(saleId, User.GetCaller(), cancellationToken);
        return Ok(SaleDetailResponse.From(sale, clock.Today));
    }

    /// <summary>Recorded sales, newest first (max 200), optionally by customer and sale-date range. Shopkeeper and Staff.</summary>
    [HttpGet]
    [Authorize(Roles = RoleSets.ShopkeeperOrStaff)]
    [ProducesResponseType<IReadOnlyList<SaleSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery] int? customerId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        IReadOnlyList<CreditSale> sales = await saleService.ListAsync(customerId, from, to, cancellationToken);
        DateOnly today = clock.Today;
        return Ok(sales.Select(s => SaleSummaryResponse.From(s, today)).ToList());
    }
}
