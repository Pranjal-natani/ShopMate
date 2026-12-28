namespace ShopMate.Business.Exceptions;

/// <summary>
/// The request conflicts with the current state of a record: another request changed it at the same time, or the
/// operation was already done (for example a payment reversed twice). Nothing was saved; the client should reload.
/// </summary>
public class ConflictException : Exception
{
    public ConflictException(string message)
        : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
