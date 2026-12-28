using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Payments;
using ShopMate.Server.Contracts;
using ShopMate.Server.Contracts.Payments;
using ShopMate.Server.Extensions;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize(Roles = UserRoles.Shopkeeper)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class PaymentsController(PaymentService paymentService, PaymentReversalService reversalService) : ControllerBase
{
    /// <summary>
    /// Reverses a mistakenly recorded payment (Shopkeeper only). The payment and its allocations are kept and marked
    /// reversed; the amounts it paid are returned to the sales it was applied to, the sales' paid amounts and statuses
    /// and the customer's outstanding balance are recalculated, and the customer is notified. A reason is required.
    /// A payment can be reversed only once. Record the correct payment afterwards with POST /api/payments.
    /// </summary>
    /// <response code="200">The payment was reversed.</response>
    /// <response code="400">The reason is missing or too long.</response>
    /// <response code="404">The payment does not exist.</response>
    /// <response code="409">The payment was already reversed, or a concurrent operation for the customer was saved first.</response>
    [HttpPost("{paymentId:int}/reversal")]
    [ProducesResponseType<ReversedPaymentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reverse(int paymentId, ReversePaymentRequest request, CancellationToken cancellationToken)
    {
        PaymentReversalResult result = await reversalService.ReverseAsync(paymentId, request.Reason, User.GetCaller(), cancellationToken);
        Business.Entities.Payment payment = result.Payment;
        return Ok(new ReversedPaymentResponse(
            payment.Id,
            payment.CustomerId,
            payment.Amount,
            payment.Method,
            payment.PaymentDate,
            DateTime.SpecifyKind(payment.ReversedAt!.Value, DateTimeKind.Utc),
            payment.ReversalReason!,
            result.OutstandingAfterReversal,
            result.Restored
                .Select(r => new RestoredAllocationResponse(r.Sale.Id, r.Amount, r.Sale.Status, r.Sale.BalanceDue))
                .ToList(),
            "Payment reversed successfully"));
    }

    /// <summary>
    /// Records a verified Cash or UPI payment and allocates it to the oldest outstanding sales first (FIFO).
    /// Shopkeeper only. No payment is processed here: the Shopkeeper confirms receipt beforehand. The
    /// Idempotency-Key header (a new UUID per payment) is required and makes retries safe: repeating the same request
    /// with the same key returns the original payment (header Idempotent-Replayed: true) instead of recording another.
    /// </summary>
    /// <param name="request">Customer, amount, method and optional payment date.</param>
    /// <param name="idempotencyKey">Required. Unique per payment (for example a UUID); 1 to 100 characters: letters, digits, '.', '_', ':' or '-'.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="201">The payment was recorded and allocated (or, for a repeated key, the original payment is returned).</response>
    /// <response code="400">Missing or invalid Idempotency-Key, invalid amount or method, future date, or the amount exceeds the outstanding balance.</response>
    /// <response code="404">The customer does not exist.</response>
    /// <response code="409">A concurrent sale or payment for the same customer was saved first (nothing was recorded, retry),
    /// or the Idempotency-Key was already used for a different request.</response>
    [HttpPost]
    [ProducesResponseType<RecordedPaymentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Record(
        RecordPaymentRequest request,
        [FromHeader(Name = IdempotencyHeaders.Key), Required] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        PaymentResult result = await paymentService.RecordAsync(
            request.CustomerId!.Value, request.Amount!.Value, request.Method!.Value, request.PaymentDate,
            User.GetCaller(), idempotencyKey, cancellationToken);
        if (result.Replayed)
        {
            Response.Headers[IdempotencyHeaders.Replayed] = "true";
        }

        RecordedPaymentResponse response = new(
            result.Payment.Id,
            result.Payment.CustomerId,
            result.Payment.Amount,
            result.Payment.Method,
            result.Payment.PaymentDate,
            result.OutstandingAfterPayment,
            // New payment: allocations are already in FIFO order. Replay: allocation ids follow insertion (FIFO) order.
            (result.Replayed ? result.Payment.Allocations.OrderBy(a => a.Id) : result.Payment.Allocations.AsEnumerable())
                .Select(a => new PaymentAllocationResponse(a.CreditSaleId, a.Amount)).ToList(),
            "Payment recorded successfully");
        return StatusCode(StatusCodes.Status201Created, response);
    }
}
