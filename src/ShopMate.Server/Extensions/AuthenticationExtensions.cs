using System.Globalization;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

using ShopMate.Business.Auth;
using ShopMate.Data.Security;
using ShopMate.Server.Filters;

namespace ShopMate.Server.Extensions;

public static class AuthenticationExtensions
{
    /// <summary>
    /// JWT bearer authentication plus a secure-by-default authorization policy:
    /// every endpoint requires an authenticated user unless it is marked [AllowAnonymous].
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured from the validated JwtOptions (see ShopMate.Data DependencyInjection).
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                JwtOptions jwt = jwtOptions.Value;

                // Keep claim names exactly as issued ("sub", "role", ...).
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSigningKeyBytes()),
                    // Only HS256 is accepted, which rules out algorithm-substitution attacks.
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    RequireSignedTokens = true,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtClaimNames.Name,
                    RoleClaimType = JwtClaimNames.Role
                };
                bearer.Events = new JwtBearerEvents { OnTokenValidated = ValidateSessionAsync };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    /// <summary>
    /// Runs after the signature and lifetime checks. Rejects tokens of users who were deactivated
    /// or who logged out after the token was issued.
    /// </summary>
    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        string? subject = context.Principal?.FindFirstValue(JwtClaimNames.Subject);
        string? stampHash = context.Principal?.FindFirstValue(JwtClaimNames.SecurityStampHash);

        string? role = context.Principal?.FindFirstValue(JwtClaimNames.Role);

        // Every ShopMate token carries exactly one known role; without it the caller could not be identified
        // (ClaimsPrincipalExtensions.GetCaller) and the request would fail later with a 500.
        if (!int.TryParse(subject, NumberStyles.None, CultureInfo.InvariantCulture, out int userId)
            || string.IsNullOrEmpty(stampHash)
            || role is null
            || !UserRoles.All.Contains(role))
        {
            context.Fail("The token is missing required claims.");
            return;
        }

        IAuthService authService = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
        SessionState? session = await authService.GetSessionAsync(userId, stampHash, context.HttpContext.RequestAborted);
        if (session is null)
        {
            context.Fail("The session is no longer valid.");
            return;
        }

        if (session.MustChangePassword)
        {
            // Server-side marker for RequirePasswordChangeFilter, taken from the database on every request (it is not
            // part of the token), so it disappears as soon as the password has been changed.
            ((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(RequirePasswordChangeFilter.ClaimType, "true"));
        }
    }
}
