using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using ShopMate.Business.Auth;
using ShopMate.Data.Identity;
using ShopMate.Data.Security;

namespace ShopMate.Tests.Unit;

public class JwtTokenServiceTests
{
    private static readonly JwtOptions Settings = new()
    {
        Issuer = "ShopMate",
        Audience = "ShopMate.Api",
        SigningKey = "unit-test-signing-key-0123456789-abcdefghijklmnop",
        AccessTokenMinutes = 60
    };

    private static readonly ApplicationUser User = new()
    {
        Id = 42,
        Email = "staff@shopmate.test",
        FullName = "Staff Member",
        SecurityStamp = "STAMP-VALUE"
    };

    [Fact]
    public void Token_contains_the_expected_claims_and_lifetime()
    {
        DateTimeOffset now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        JwtTokenService service = new(Options.Create(Settings), new FixedTimeProvider(now));

        (string token, DateTimeOffset expiresAt) = service.CreateToken(User, UserRoles.Staff);
        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);

        Assert.Equal("42", jwt.Subject);
        Assert.Equal("ShopMate", jwt.Issuer);
        Assert.Equal("ShopMate.Api", Assert.Single(jwt.Audiences));
        Assert.Equal(UserRoles.Staff, jwt.GetClaim(JwtClaimNames.Role).Value);
        Assert.Equal("staff@shopmate.test", jwt.GetClaim(JwtClaimNames.Email).Value);
        Assert.Equal(JwtTokenService.HashSecurityStamp("STAMP-VALUE"), jwt.GetClaim(JwtClaimNames.SecurityStampHash).Value);
        Assert.False(string.IsNullOrEmpty(jwt.Id));
        Assert.Equal(now.AddMinutes(60), expiresAt);
        Assert.Equal(now.AddMinutes(60).UtcDateTime, jwt.ValidTo);
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Alg);
    }

    [Fact]
    public async Task Token_validates_only_with_the_right_key_issuer_audience_and_time()
    {
        JwtTokenService service = new(Options.Create(Settings), TimeProvider.System);
        (string token, _) = service.CreateToken(User, UserRoles.Staff);
        JsonWebTokenHandler handler = new();

        Assert.True((await handler.ValidateTokenAsync(token, Parameters())).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters(key: "a-different-signing-key-0123456789-abcdefghij"))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters(issuer: "Other"))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters(audience: "Other"))).IsValid);

        JwtTokenService pastService = new(
            Options.Create(Settings), new FixedTimeProvider(DateTimeOffset.UtcNow.AddHours(-2)));
        (string expired, _) = pastService.CreateToken(User, UserRoles.Staff);
        Assert.False((await handler.ValidateTokenAsync(expired, Parameters())).IsValid);
    }

    [Fact]
    public void Security_stamp_hash_is_stable_and_changes_with_the_stamp()
    {
        Assert.Equal(JwtTokenService.HashSecurityStamp("A"), JwtTokenService.HashSecurityStamp("A"));
        Assert.NotEqual(JwtTokenService.HashSecurityStamp("A"), JwtTokenService.HashSecurityStamp("B"));
        Assert.DoesNotContain("STAMP-VALUE", JwtTokenService.HashSecurityStamp("STAMP-VALUE"), StringComparison.Ordinal);
    }

    private static TokenValidationParameters Parameters(string? key = null, string? issuer = null, string? audience = null)
    {
        return new TokenValidationParameters
        {
            ValidIssuer = issuer ?? Settings.Issuer,
            ValidAudience = audience ?? Settings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(key ?? Settings.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
