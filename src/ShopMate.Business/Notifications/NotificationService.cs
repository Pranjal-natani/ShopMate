using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Business.Notifications;

public sealed class NotificationService(
    ICustomerRepository customers,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    public const int MaxResults = 100;

    /// <summary>Newest first. A login that is not linked to a customer record has no notifications.</summary>
    public async Task<IReadOnlyList<Notification>> ListAsync(Caller caller, bool unreadOnly, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetByUserIdAsync(caller.UserId, cancellationToken);
        return customer is null
            ? []
            : await notifications.ListForCustomerAsync(customer.Id, unreadOnly, MaxResults, cancellationToken);
    }

    public async Task<Notification> MarkReadAsync(int notificationId, Caller caller, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetByUserIdAsync(caller.UserId, cancellationToken);
        Notification? notification = await notifications.GetByIdAsync(notificationId, cancellationToken);
        if (customer is null || notification is null || notification.CustomerId != customer.Id)
        {
            throw new NotFoundException($"Notification {notificationId} was not found.");
        }

        if (!notification.IsRead)
        {
            notification.MarkRead(clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return notification;
    }

    /// <returns>Number of notifications that were unread.</returns>
    public async Task<int> MarkAllReadAsync(Caller caller, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetByUserIdAsync(caller.UserId, cancellationToken);
        if (customer is null)
        {
            return 0;
        }

        IReadOnlyList<Notification> unread = await notifications.ListUnreadForCustomerAsync(customer.Id, cancellationToken);
        DateTime now = clock.UtcNow;
        foreach (Notification notification in unread)
        {
            notification.MarkRead(now);
        }

        if (unread.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return unread.Count;
    }
}
