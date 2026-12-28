using ShopMate.Business.Enums;
using ShopMate.Business.Ledger;
using ShopMate.Server.Contracts.Payments;
using ShopMate.Server.Contracts.Sales;

namespace ShopMate.Server.Contracts.Ledger;

/// <summary>GET /api/customers/{id}/ledger: credit position plus complete purchase and payment history.</summary>
public sealed record LedgerResponse(
    int CustomerId,
    string Name,
    string Phone,
    CustomerStatus Status,
    decimal CreditLimit,
    decimal Outstanding,
    decimal AvailableCredit,
    decimal OverdueAmount,
    DateOnly AsOf,
    IReadOnlyList<SaleDetailResponse> Purchases,
    IReadOnlyList<PaymentResponse> Payments)
{
    public static LedgerResponse From(CustomerLedger ledger)
    {
        return new LedgerResponse(
            ledger.Customer.Id,
            ledger.Customer.Name,
            ledger.Customer.Phone,
            ledger.Customer.Status,
            ledger.Customer.CreditLimit,
            ledger.Customer.OutstandingBalance,
            ledger.Customer.AvailableCredit,
            ledger.OverdueAmount,
            ledger.Today,
            ledger.Sales.Select(s => SaleDetailResponse.From(s, ledger.Today)).ToList(),
            ledger.Payments.Select(PaymentResponse.From).ToList());
    }
}

/// <summary>
/// One sale in GET /api/customers/{id}/dues. DaysUntilDue is the number of days from today to the due date
/// (negative when overdue).
/// </summary>
public sealed record DueItemResponse(
    int SaleId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    SaleStatus Status,
    DueStatus DueStatus,
    int DaysUntilDue);

/// <summary>GET /api/customers/{id}/dues: sale-wise due dates and payment status.</summary>
public sealed record DuesResponse(
    int CustomerId,
    DateOnly AsOf,
    decimal TotalOutstanding,
    decimal OverdueAmount,
    decimal DueSoonAmount,
    IReadOnlyList<DueItemResponse> Sales)
{
    public static DuesResponse From(CustomerLedger ledger)
    {
        return new DuesResponse(
            ledger.Customer.Id,
            ledger.Today,
            ledger.Customer.OutstandingBalance,
            ledger.OverdueAmount,
            ledger.DueSoonAmount,
            ledger.Sales
                .OrderBy(s => s.DueDate)
                .ThenBy(s => s.Id)
                .Select(s => new DueItemResponse(
                    s.Id, s.SaleDate, s.DueDate, s.TotalAmount, s.PaidAmount, s.BalanceDue, s.Status,
                    ledger.DueStatusOf(s), s.DueDate.DayNumber - ledger.Today.DayNumber))
                .ToList());
    }
}
