namespace ShopMate.Business.Exceptions;

/// <summary>
/// Thrown when a request is valid technically but breaks a business rule,
/// for example "customer is blocked" or "amount exceeds available credit".
/// The message is written for the end user, so it is safe to show to them as is.
/// </summary>
public class BusinessException : Exception
{
    public BusinessException(string message)
        : base(message)
    {
    }

    public BusinessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
