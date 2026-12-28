namespace ShopMate.Business.Exceptions;

/// <summary>
/// The requested record does not exist, or the caller is not allowed to see it. Both cases are reported the same
/// way so that callers cannot probe for records they do not own.
/// </summary>
public class NotFoundException : Exception
{
    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
