using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public decimal CreditLimit { get; set; }

    /// <summary>
    /// Sum of OutstandingAmount over this customer's sales. Changed only by the credit-sale and
    /// payment operations, in the same transaction as the sale or payment.
    /// </summary>
    public decimal OutstandingBalance { get; set; }

    /// <summary>
    /// CreditLimit - OutstandingBalance. Not stored. May be negative when the Shopkeeper lowers the
    /// limit below the outstanding balance; new credit sales are then rejected.
    /// </summary>
    public decimal AvailableCredit => CreditLimit - OutstandingBalance;

    public CustomerStatus Status { get; set; } = CustomerStatus.Active;

    /// <summary>The customer's login account, if one has been created.</summary>
    public int? UserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public int CreatedByUserId { get; set; }

    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Every sale, payment and credit-limit change updates this row,
    /// so concurrent financial operations for the same customer cannot both succeed.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    public List<CreditSale> Sales { get; } = [];

    public List<Payment> Payments { get; } = [];
}
