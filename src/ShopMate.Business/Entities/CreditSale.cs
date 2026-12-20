using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

public class CreditSale
{
    /// <summary>Fixed credit period: every sale is due 7 calendar days after the sale date.</summary>
    public const int CreditPeriodDays = 7;

    // Used by EF Core when loading from the database.
    private CreditSale()
    {
    }

    /// <summary>
    /// Creates a sale. The due date is always calculated here and cannot be supplied or changed later.
    /// </summary>
    /// <param name="saleDate">Today's date in the shop's time zone.</param>
    public CreditSale(int customerId, DateOnly saleDate, int createdByUserId, DateTime createdAt)
    {
        CustomerId = customerId;
        SaleDate = saleDate;
        DueDate = saleDate.AddDays(CreditPeriodDays);
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
    }

    public int Id { get; private set; }

    public int CustomerId { get; private set; }

    public DateOnly SaleDate { get; private set; }

    /// <summary>SaleDate + 7 days. No setter: the Shopkeeper cannot modify it.</summary>
    public DateOnly DueDate { get; private set; }

    public decimal TotalAmount { get; set; }

    /// <summary>Sum of the payment allocations against this sale.</summary>
    public decimal PaidAmount { get; set; }

    /// <summary>TotalAmount - PaidAmount, computed by the database (persisted computed column).</summary>
    public decimal OutstandingAmount { get; private set; }

    public SaleStatus Status { get; set; } = SaleStatus.Unpaid;

    public DateTime CreatedAt { get; private set; }

    /// <summary>The Shopkeeper or Staff member who recorded the sale.</summary>
    public int CreatedByUserId { get; private set; }

    public Customer Customer { get; private set; } = null!;

    public List<CreditSaleItem> Items { get; } = [];

    public List<PaymentAllocation> Allocations { get; } = [];
}
