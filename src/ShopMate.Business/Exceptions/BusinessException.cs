namespace ShopMate.Business.Exceptions;

/// <summary>
/// Thrown when a request is valid technically but breaks a business rule,
/// for example "customer is blocked" or "amount exceeds available credit".
/// The message is written for the end user, so it is safe to show in an API response.
/// This class knows nothing about HTTP; the web layer decides how to present it.
/// </summary>
public class BusinessException : Exception
{
    public BusinessException(string message)
        : base(message)
    {
    }
}
