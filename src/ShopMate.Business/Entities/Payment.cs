using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>
/// A verified payment recorded by the Shopkeeper. Never deleted and its amount, method, date and allocations are
/// never changed. A mistaken payment is reversed instead (<see cref="Reverse"/>): the record and its allocations stay
/// as history, and the amounts it had paid are returned to the sales it was allocated to.
/// </summary>
public class Payment
{
    public const int MaxReasonLength = 500;

    public int Id { get; init; }

    public int CustomerId { get; init; }

    /// <summary>Must be positive and not exceed the customer's outstanding balance.</summary>
    public decimal Amount { get; init; }

    public PaymentMethod Method { get; init; }

    public DateOnly PaymentDate { get; init; }

    public DateTime CreatedAt { get; init; }

    public int RecordedByUserId { get; init; }

    public Customer Customer { get; init; } = null!;

    /// <summary>Client-supplied Idempotency-Key. Required and unique: repeating it returns this payment.</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    /// <summary>SHA-256 fingerprint (64 hex characters) of the original request.</summary>
    public string IdempotencyRequestHash { get; init; } = string.Empty;

    /// <summary>FIFO allocations; their amounts always add up to <see cref="Amount"/>, also after a reversal.</summary>
    public List<PaymentAllocation> Allocations { get; } = [];

    /// <summary>When the payment was reversed (UTC); null while it is valid. Also a concurrency token.</summary>
    public DateTime? ReversedAt { get; private set; }

    /// <summary>The Shopkeeper who reversed the payment.</summary>
    public int? ReversedByUserId { get; private set; }

    /// <summary>Why the payment was reversed (required for a reversal).</summary>
    public string? ReversalReason { get; private set; }

    /// <summary>A reversed payment no longer counts towards any sale's paid amount or any report total.</summary>
    public bool IsReversed => ReversedAt is not null;

    /// <summary>Marks the payment as reversed. The caller returns the allocated amounts to the sales.</summary>
    public void Reverse(int userId, DateTime reversedAtUtc, string reason)
    {
        if (IsReversed)
        {
            throw new InvalidOperationException($"Payment {Id} has already been reversed.");
        }

        ReversedAt = reversedAtUtc;
        ReversedByUserId = userId;
        ReversalReason = reason;
    }
}
