namespace ShopMate.Data.Security;

/// <summary>Claim names used in ShopMate access tokens (inbound claim mapping is disabled).</summary>
public static class JwtClaimNames
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
    public const string TokenId = "jti";

    /// <summary>SHA-256 hash of the user's Identity security stamp; changes on logout.</summary>
    public const string SecurityStampHash = "sstamp";
}
