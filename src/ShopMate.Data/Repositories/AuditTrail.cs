using System.Text.Json;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class AuditTrail(ShopMateDbContext dbContext, TimeProvider timeProvider) : IAuditTrail
{
    public void Record(int? userId, string action, string entityType, string entityId, object? details = null)
    {
        // Only added to the context: it is saved in the same SaveChanges/transaction as the audited change.
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is null ? null : JsonSerializer.Serialize(details),
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        });
    }
}
