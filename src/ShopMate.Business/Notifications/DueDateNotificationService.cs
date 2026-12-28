using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Formatting;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Business.Notifications;

public sealed record DueDateCheckResult(DateOnly Today, int DueSoonCreated, int OverdueCreated, bool SkippedBecauseOfConcurrentRun);

/// <summary>
/// Scheduled due-date check: creates one DUE_SOON reminder per unpaid sale entering the reminder window
/// and one OVERDUE notification per unpaid sale past its stored due date. Safe to run any number of times.
/// </summary>
public sealed class DueDateNotificationService(
    ICreditSaleRepository sales,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    NotificationSettings settings,
    ShopClock clock)
{
    public async Task<DueDateCheckResult> RunAsync(CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today;
        try
        {
            return await CreateMissingAsync(today, concurrentRunDetected: false, cancellationToken);
        }
        catch (DuplicateValueException)
        {
            // Another run created some of these at the same moment (unique index on CreditSaleId + Type), so nothing
            // from this batch was saved. Query again: the other run's notifications are now excluded.
            unitOfWork.DiscardChanges();
        }

        try
        {
            return await CreateMissingAsync(today, concurrentRunDetected: true, cancellationToken);
        }
        catch (DuplicateValueException)
        {
            // Still racing; the next scheduled run picks up whatever is missing.
            unitOfWork.DiscardChanges();
            return new DueDateCheckResult(today, 0, 0, true);
        }
    }

    private async Task<DueDateCheckResult> CreateMissingAsync(DateOnly today, bool concurrentRunDetected, CancellationToken cancellationToken)
    {
        // Sales already past due get only the OVERDUE notification, not a late reminder.
        IReadOnlyList<CreditSale> dueSoon = await sales.GetOpenSalesWithoutNotificationAsync(
            today, today.AddDays(settings.DueSoonDays), NotificationType.DueSoon, cancellationToken);
        IReadOnlyList<CreditSale> overdue = await sales.GetOpenSalesWithoutNotificationAsync(
            null, today.AddDays(-1), NotificationType.Overdue, cancellationToken);

        foreach (CreditSale sale in dueSoon)
        {
            string when = sale.DueDate == today ? "today" : $"on {DisplayFormat.Date(sale.DueDate)}";
            Add(sale, NotificationType.DueSoon,
                $"Reminder: {DisplayFormat.Money(sale.BalanceDue)} for purchase #{sale.Id} is due {when}.");
        }

        foreach (CreditSale sale in overdue)
        {
            Add(sale, NotificationType.Overdue,
                $"Overdue: {DisplayFormat.Money(sale.BalanceDue)} for purchase #{sale.Id} was due on {DisplayFormat.Date(sale.DueDate)}.");
        }

        if (dueSoon.Count + overdue.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new DueDateCheckResult(today, dueSoon.Count, overdue.Count, concurrentRunDetected);
    }

    private void Add(CreditSale sale, NotificationType type, string message)
    {
        notifications.Add(new Notification
        {
            CustomerId = sale.CustomerId,
            Type = type,
            CreditSaleId = sale.Id,
            Message = message,
            CreatedAt = clock.UtcNow
        });
    }
}
