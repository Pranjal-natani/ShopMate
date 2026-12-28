using System.Globalization;
using System.Security.Claims;

using ShopMate.Business.Auth;
using ShopMate.Data.Security;

namespace ShopMate.Server.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Caller GetCaller(this ClaimsPrincipal user)
    {
        string role = user.FindFirstValue(JwtClaimNames.Role)
            ?? throw new InvalidOperationException("The authenticated user has no role claim.");
        return new Caller(user.GetUserId(), role);
    }

    /// <summary>The authenticated user's id. Only valid on endpoints that require authentication.</summary>
    public static int GetUserId(this ClaimsPrincipal user)
    {
        string subject = user.FindFirstValue(JwtClaimNames.Subject)
            ?? throw new InvalidOperationException("The authenticated user has no subject claim.");
        return int.Parse(subject, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
