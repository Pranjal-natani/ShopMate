using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

public interface INotificationRepository
{
    void Add(Notification notification);

    /// <summary>Read-only, newest first.</summary>
    Task<IReadOnlyList<Notification>> ListForCustomerAsync(
        int customerId, bool unreadOnly, int maxResults, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<Notification?> GetByIdAsync(int notificationId, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<IReadOnlyList<Notification>> ListUnreadForCustomerAsync(int customerId, CancellationToken cancellationToken);
}
