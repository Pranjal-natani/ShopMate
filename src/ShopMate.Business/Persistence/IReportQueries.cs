using ShopMate.Business.Reports;

namespace ShopMate.Business.Persistence;

/// <summary>Read-only report queries, executed in the database.</summary>
public interface IReportQueries
{
    Task<ReportSummary> GetSummaryAsync(DateOnly from, DateOnly to, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Credit sales with SaleDate between <paramref name="from"/> and <paramref name="to"/> (inclusive), oldest first.</summary>
    Task<IReadOnlyList<SalesReportRow>> GetSalesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Payments with PaymentDate between <paramref name="from"/> and <paramref name="to"/> (inclusive), oldest first.</summary>
    Task<IReadOnlyList<PaymentReportRow>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Customers with an outstanding balance now, with their overdue part as of <paramref name="today"/>, largest first.</summary>
    Task<IReadOnlyList<OutstandingReportRow>> GetOutstandingAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Unpaid sales whose due date is before <paramref name="today"/>, oldest due date first.</summary>
    Task<IReadOnlyList<OverdueReportRow>> GetOverdueAsync(DateOnly today, CancellationToken cancellationToken);
}
