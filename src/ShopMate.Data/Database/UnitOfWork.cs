using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;

namespace ShopMate.Data.Database;

internal sealed class UnitOfWork(ShopMateDbContext dbContext) : IUnitOfWork
{
    private const string ConcurrentChangeMessage = "The record was changed by another request. Reload it and try again.";
    private const string DeadlockMessage = "The request conflicted with another request at the same time. Nothing was saved; please try again.";

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // A concurrency token (for example Customer.RowVersion) did not match: another request changed the row
            // first. Nothing was saved.
            throw new ConflictException(ConcurrentChangeMessage, exception);
        }
        catch (DbUpdateException exception) when (DbExceptionClassifier.IsUniqueViolation(exception, out string? indexName))
        {
            throw new DuplicateValueException(indexName, exception);
        }
        catch (DbUpdateException exception) when (DbExceptionClassifier.IsDeadlock(exception))
        {
            throw new ConflictException(DeadlockMessage, exception);
        }
    }

    public void DiscardChanges()
    {
        dbContext.ChangeTracker.Clear();
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            // The outermost call owns the transaction and handles deadlocks.
            return await operation(cancellationToken);
        }

        try
        {
            // Disposing without Commit rolls everything back, including on exceptions.
            await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            T result = await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception exception) when (DbExceptionClassifier.IsDeadlock(exception))
        {
            // Covers deadlocks raised by queries and by Identity's own saves inside the operation.
            throw new ConflictException(DeadlockMessage, exception);
        }
    }
}
