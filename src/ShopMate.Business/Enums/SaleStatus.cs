namespace ShopMate.Business.Enums;

/// <summary>
/// Payment state of a credit sale. "Overdue" is not a status: it is derived from
/// DueDate and today's date, so it can never become stale.
/// </summary>
public enum SaleStatus
{
    Unpaid,
    PartiallyPaid,
    Paid
}
