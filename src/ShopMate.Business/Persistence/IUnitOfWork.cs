namespace ShopMate.Business.Persistence;

/// <summary>Saves the changes made through the repositories of the current request.</summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Throws <see cref="Exceptions.ConflictException"/> when another request changed the same record
    /// (row version mismatch) and <see cref="Exceptions.DuplicateValueException"/> on a unique-index violation.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="operation"/> in one database transaction: either every change is committed or none is.
    /// Joins the current transaction if one is already open.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);

    /// <summary>
    /// Forgets all unsaved changes of the current request (for example after a rolled-back transaction), so that
    /// following reads return the committed database state.
    /// </summary>
    void DiscardChanges();
}
