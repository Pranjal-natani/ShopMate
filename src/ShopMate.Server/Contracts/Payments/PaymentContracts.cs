using System.ComponentModel.DataAnnotations;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Server.Contracts.Payments;

/// <summary>A payment already received and verified by the Shopkeeper (no payment gateway).</summary>
public sealed class RecordPaymentRequest
{
    /// <example>201</example>
    [Required]
    public int? CustomerId { get; init; }

    /// <summary>Greater than zero, at most 2 decimal places, not more than the customer's outstanding balance.</summary>
    /// <example>100.00</example>
    [Required]
    public decimal? Amount { get; init; }

    /// <summary>CASH or UPI.</summary>
    /// <example>UPI</example>
    [Required]
    public PaymentMethod? Method { get; init; }

    /// <summary>Date the money was received. Defaults to today; cannot be in the future.</summary>
    /// <example>2026-12-10</example>
    public DateOnly? PaymentDate { get; init; }
}

/// <summary>Part of a payment applied to one sale (FIFO: oldest sale first).</summary>
public sealed record PaymentAllocationResponse(int SaleId, decimal Amount);

/// <summary>Response of POST /api/payments.</summary>
public sealed record RecordedPaymentResponse(
    int PaymentId,
    int CustomerId,
    decimal Amount,
    PaymentMethod Method,
    DateOnly PaymentDate,
    decimal OutstandingAfterPayment,
    IReadOnlyList<PaymentAllocationResponse> Allocations,
    string Message);

/// <summary>A payment in the customer ledger.</summary>
public sealed record PaymentResponse(
    int PaymentId,
    decimal Amount,
    PaymentMethod Method,
    DateOnly PaymentDate,
    DateTime RecordedAt,
    IReadOnlyList<PaymentAllocationResponse> Allocations,
    bool IsReversed,
    DateTime? ReversedAt,
    string? ReversalReason)
{
    public static PaymentResponse From(Payment payment)
    {
        return new PaymentResponse(
            payment.Id,
            payment.Amount,
            payment.Method,
            payment.PaymentDate,
            payment.CreatedAt,
            // Allocation ids are assigned in FIFO order (oldest sale first). Kept for reversed payments as history.
            payment.Allocations.OrderBy(a => a.Id).Select(a => new PaymentAllocationResponse(a.CreditSaleId, a.Amount)).ToList(),
            payment.IsReversed,
            payment.ReversedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
            payment.ReversalReason);
    }
}

/// <summary>Reverses a mistakenly recorded payment (Shopkeeper only).</summary>
public sealed class ReversePaymentRequest
{
    /// <summary>Why the payment is reversed (required). Shown to the customer in their payment history.</summary>
    /// <example>Recorded 5000 instead of 500</example>
    [Required]
    [StringLength(Payment.MaxReasonLength)]
    public string? Reason { get; init; }
}

/// <summary>An amount the reversal returned to one sale, and that sale's state afterwards.</summary>
public sealed record RestoredAllocationResponse(int SaleId, decimal Amount, SaleStatus SaleStatus, decimal SaleOutstanding);

/// <summary>Response of POST /api/payments/{paymentId}/reversal.</summary>
public sealed record ReversedPaymentResponse(
    int PaymentId,
    int CustomerId,
    decimal Amount,
    PaymentMethod Method,
    DateOnly PaymentDate,
    DateTime ReversedAt,
    string ReversalReason,
    decimal OutstandingAfterReversal,
    IReadOnlyList<RestoredAllocationResponse> RestoredAllocations,
    string Message);
