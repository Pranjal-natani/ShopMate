using Microsoft.AspNetCore.Identity;

namespace ShopMate.Data.Identity;

/// <summary>
/// Login account for Admin, Shopkeeper, Staff and Customer users (ASP.NET Core Identity, integer keys).
/// Lives in the Data project so that ShopMate.Business does not depend on Identity.
/// </summary>
public class ApplicationUser : IdentityUser<int>
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Whether the account may log in. Independent of Customer.Status:
    /// blocking a customer stops new credit purchases but does not change this flag.
    /// </summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    /// <summary>Null only for the seeded Admin.</summary>
    public int? CreatedByUserId { get; set; }

    /// <summary>
    /// The password was set by someone else (the Shopkeeper, for a customer login). Until the user changes it with
    /// POST /api/auth/change-password, only the /api/auth endpoints can be used. Cleared by a successful change.
    /// </summary>
    public bool MustChangePassword { get; set; }
}
