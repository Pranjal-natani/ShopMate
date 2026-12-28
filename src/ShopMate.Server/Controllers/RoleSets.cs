using ShopMate.Business.Auth;

namespace ShopMate.Server.Controllers;

/// <summary>Role combinations for [Authorize(Roles = ...)], defined once so every endpoint grants the same set.</summary>
internal static class RoleSets
{
    public const string ShopkeeperOrStaff = UserRoles.Shopkeeper + "," + UserRoles.Staff;

    public const string ShopkeeperOrCustomer = UserRoles.Shopkeeper + "," + UserRoles.Customer;

    public const string ShopkeeperStaffOrCustomer = ShopkeeperOrStaff + "," + UserRoles.Customer;
}
