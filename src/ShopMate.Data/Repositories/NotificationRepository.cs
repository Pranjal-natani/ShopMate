using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class NotificationRepository(ShopMateDbContext dbContext) : INotificationRepository
{
    public void Add(Notification notification)
    {
        dbContext.Notifications.Add(notification);
    }

    public async Task<IReadOnlyList<Notification>> ListForCustomerAsync(
        int customerId, bool unreadOnly, int maxResults, CancellationToken cancellationToken)
    {
        // Uses IX_Notifications_CustomerId_IsRead_CreatedAt.
        IQueryable<Notification> query = dbContext.Notifications.AsNoTracking().Where(n => n.CustomerId == customerId);
        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Take(maxResults)
            .ToListAsync(cancellationToken);
    }

    public Task<Notification?> GetByIdAsync(int notificationId, CancellationToken cancellationToken)
    {
        return dbContext.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);
    }

    public async Task<IReadOnlyList<Notification>> ListUnreadForCustomerAsync(int customerId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(n => n.CustomerId == customerId && !n.IsRead)
            .ToListAsync(cancellationToken);
    }
}
