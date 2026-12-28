namespace ShopMate.Business.Persistence;

/// <summary>
/// Records important operations (who, what, when). The entry is saved together with the operation's other
/// changes by the next <see cref="IUnitOfWork.SaveChangesAsync"/> call, so it is never saved on its own.
/// </summary>
public interface IAuditTrail
{
    /// <param name="details">Serialized to JSON. Must never contain passwords or tokens.</param>
    void Record(int? userId, string action, string entityType, string entityId, object? details = null);
}
