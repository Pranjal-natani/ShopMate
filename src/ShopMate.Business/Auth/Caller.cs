namespace ShopMate.Business.Auth;

/// <summary>The authenticated user performing an operation. Used for audit records and ownership rules.</summary>
public sealed record Caller(int UserId, string Role)
{
    public bool IsCustomer => Role == UserRoles.Customer;
}
