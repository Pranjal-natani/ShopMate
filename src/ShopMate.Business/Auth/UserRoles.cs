namespace ShopMate.Business.Auth;

/// <summary>
/// The four ShopMate roles. Each user has exactly one role.
/// The names are persisted and used for authorization, so renaming one breaks existing accounts and policies.
/// </summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Shopkeeper = "Shopkeeper";
    public const string Staff = "Staff";
    public const string Customer = "Customer";

    public static IReadOnlyList<string> All { get; } = [Admin, Shopkeeper, Staff, Customer];
}
