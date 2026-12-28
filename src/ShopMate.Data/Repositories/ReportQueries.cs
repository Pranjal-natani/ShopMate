using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Persistence;
using ShopMate.Business.Reports;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class ReportQueries(ShopMateDbContext dbContext) : IReportQueries
{
    public async Task<ReportSummary> GetSummaryAsync(DateOnly from, DateOnly to, DateOnly today, CancellationToken cancellationToken)
    {
        // All sums are computed by SQL Server on decimal(18,2) columns (no floating point).
        IQueryable<CreditSale> periodSales = dbContext.CreditSales.AsNoTracking()
            .Where(s => s.SaleDate >= from && s.SaleDate <= to);
        // Reversed payments were mistakes: they count neither as received money nor as payments.
        IQueryable<Payment> periodPayments = dbContext.Payments.AsNoTracking()
            .Where(p => p.PaymentDate >= from && p.PaymentDate <= to && p.ReversedAt == null);
        IQueryable<CreditSale> overdue = dbContext.CreditSales.AsNoTracking()
            .Where(s => s.Status != SaleStatus.Paid && s.DueDate < today);

        decimal totalSales = await periodSales.SumAsync(s => s.TotalAmount, cancellationToken);
        int salesCount = await periodSales.CountAsync(cancellationToken);
        decimal paymentsReceived = await periodPayments.SumAsync(p => p.Amount, cancellationToken);
        int paymentsCount = await periodPayments.CountAsync(cancellationToken);
        decimal cash = await periodPayments.Where(p => p.Method == PaymentMethod.Cash).SumAsync(p => p.Amount, cancellationToken);
        decimal upi = await periodPayments.Where(p => p.Method == PaymentMethod.Upi).SumAsync(p => p.Amount, cancellationToken);
        decimal totalOutstanding = await dbContext.Customers.AsNoTracking().SumAsync(c => c.OutstandingBalance, cancellationToken);
        decimal overdueOutstanding = await overdue.SumAsync(s => s.TotalAmount - s.PaidAmount, cancellationToken);
        int overdueCount = await overdue.CountAsync(cancellationToken);
        int overdueCustomers = await overdue.Select(s => s.CustomerId).Distinct().CountAsync(cancellationToken);

        return new ReportSummary(
            from, to, today,
            totalSales, salesCount,
            paymentsReceived, paymentsCount, cash, upi,
            totalOutstanding, overdueOutstanding, overdueCount, overdueCustomers);
    }

    public async Task<IReadOnlyList<SalesReportRow>> GetSalesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        (DateOnly start, DateOnly end) = (from, to); // 'from' is a keyword inside query expressions
        return await (
                from s in dbContext.CreditSales.AsNoTracking()
                join c in dbContext.Customers on s.CustomerId equals c.Id
                where s.SaleDate >= start && s.SaleDate <= end
                orderby s.SaleDate, s.Id
                select new SalesReportRow(
                    s.Id, s.SaleDate, s.DueDate, c.Id, c.Name, s.TotalAmount, s.PaidAmount, s.TotalAmount - s.PaidAmount, s.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentReportRow>> GetPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        (DateOnly start, DateOnly end) = (from, to);
        return await (
                from p in dbContext.Payments.AsNoTracking()
                join c in dbContext.Customers on p.CustomerId equals c.Id
                where p.PaymentDate >= start && p.PaymentDate <= end
                orderby p.PaymentDate, p.Id
                select new PaymentReportRow(p.Id, p.PaymentDate, c.Id, c.Name, p.Method, p.Amount, p.ReversedAt != null))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutstandingReportRow>> GetOutstandingAsync(DateOnly today, CancellationToken cancellationToken)
    {
        return await dbContext.Customers.AsNoTracking()
            .Where(c => c.OutstandingBalance > 0)
            .OrderByDescending(c => c.OutstandingBalance)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new OutstandingReportRow(
                c.Id,
                c.Name,
                c.Phone,
                c.Status,
                c.CreditLimit,
                c.OutstandingBalance,
                c.CreditLimit - c.OutstandingBalance,
                dbContext.CreditSales
                    .Where(s => s.CustomerId == c.Id && s.Status != SaleStatus.Paid && s.DueDate < today)
                    .Sum(s => s.TotalAmount - s.PaidAmount)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OverdueReportRow>> GetOverdueAsync(DateOnly today, CancellationToken cancellationToken)
    {
        // Uses the filtered index IX_CreditSales_Open_DueDate (unpaid sales only).
        var rows = await (
                from s in dbContext.CreditSales.AsNoTracking()
                join c in dbContext.Customers on s.CustomerId equals c.Id
                where s.Status != SaleStatus.Paid && s.DueDate < today
                orderby s.DueDate, s.Id
                select new { s.Id, CustomerId = c.Id, c.Name, c.Phone, s.SaleDate, s.DueDate, s.TotalAmount, s.PaidAmount })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new OverdueReportRow(
                r.Id, r.CustomerId, r.Name, r.Phone, r.SaleDate, r.DueDate, today.DayNumber - r.DueDate.DayNumber,
                r.TotalAmount, r.PaidAmount, r.TotalAmount - r.PaidAmount))
            .ToList();
    }
}
