using System.Text;

namespace ShopMate.Data.Security;

/// <summary>
/// "Jwt" configuration section. Issuer, Audience and lifetime live in appsettings.json;
/// SigningKey is a secret and must come from User Secrets or the Jwt__SigningKey environment variable.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HS256 needs a key of at least 256 bits.</summary>
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 60;

    public byte[] GetSigningKeyBytes()
    {
        return Encoding.UTF8.GetBytes(SigningKey);
    }
}
