using ShopMate.Business.Persistence;

namespace ShopMate.Tests.Unit;

/// <summary>Runs transactional operations directly and counts saves. Optionally fails the next save.</summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Exception? FailNextSaveWith { get; set; }

    /// <summary>Fails every save with this exception.</summary>
    public Exception? FailSavesWith { get; set; }

    public int DiscardCount { get; private set; }

    public void DiscardChanges()
    {
        DiscardCount++;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (FailNextSaveWith is { } failure)
        {
            FailNextSaveWith = null;
            throw failure;
        }

        if (FailSavesWith is { } always)
        {
            throw always;
        }

        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        return operation(cancellationToken);
    }
}
