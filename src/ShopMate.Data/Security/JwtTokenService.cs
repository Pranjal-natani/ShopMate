using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using ShopMate.Data.Identity;

namespace ShopMate.Data.Security;

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public (string Token, DateTimeOffset ExpiresAt) CreateToken(ApplicationUser user, string role)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(_options.GetSigningKeyBytes()), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtClaimNames.Subject] = user.Id.ToString(CultureInfo.InvariantCulture),
                [JwtClaimNames.Email] = user.Email ?? string.Empty,
                [JwtClaimNames.Name] = user.FullName,
                [JwtClaimNames.Role] = role,
                [JwtClaimNames.TokenId] = Guid.NewGuid().ToString("N"),
                [JwtClaimNames.SecurityStampHash] = HashSecurityStamp(user.SecurityStamp)
            }
        };

        return (_handler.CreateToken(descriptor), expiresAt);
    }

    /// <summary>
    /// The token carries only a hash of the security stamp, so the raw Identity value is never exposed.
    /// </summary>
    public static string HashSecurityStamp(string? securityStamp)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? string.Empty));
        return Base64UrlEncoder.Encode(hash);
    }
}
