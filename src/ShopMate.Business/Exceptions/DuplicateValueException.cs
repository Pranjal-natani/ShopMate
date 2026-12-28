namespace ShopMate.Business.Exceptions;

/// <summary>
/// A value that must be unique already exists (for example two requests creating the same email at the same
/// moment, which the pre-checks cannot catch). Services may catch it and rethrow a more specific message.
/// </summary>
public class DuplicateValueException : BusinessException
{
    private const string DefaultMessage = "A record with the same value already exists.";

    public DuplicateValueException(string? indexName)
        : base(DefaultMessage)
    {
        IndexName = indexName;
    }

    public DuplicateValueException(string? indexName, Exception innerException)
        : base(DefaultMessage, innerException)
    {
        IndexName = indexName;
    }

    /// <summary>Name of the violated unique index, when the database reports it.</summary>
    public string? IndexName { get; }
}
