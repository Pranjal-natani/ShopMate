namespace ShopMate.Business.Enums;

/// <summary>
/// Controls whether a customer may make new credit purchases.
/// Independent of the customer's login account (ApplicationUser.IsActive):
/// blocking a customer does not disable their login.
/// </summary>
public enum CustomerStatus
{
    Active,
    Inactive,
    Blocked
}
