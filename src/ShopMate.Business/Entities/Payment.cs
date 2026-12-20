using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>A verified payment recorded by the Shopkeeper. Never updated or deleted.</summary>
public class Payment
{
    public int Id { get; set; }

    public int CustomerId { get; set; }

    /// <summary>Must be positive and not exceed the customer's outstanding balance.</summary>
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; }

    public DateOnly PaymentDate { get; set; }

    public DateTime CreatedAt { get; set; }

    public int RecordedByUserId { get; set; }

    public Customer Customer { get; set; } = null!;

    /// <summary>FIFO allocations; their amounts always add up to <see cref="Amount"/>.</summary>
    public List<PaymentAllocation> Allocations { get; } = [];
}
