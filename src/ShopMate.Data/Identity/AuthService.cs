using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ShopMate.Business.Auth;
using ShopMate.Business.Exceptions;
using ShopMate.Data.Database;
using ShopMate.Data.Security;

namespace ShopMate.Data.Identity;

internal sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    ShopMateDbContext dbContext,
    JwtTokenService tokenService,
    ILogger<AuthService> logger) : IAuthService
{
    public async Task<LoginResult?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // Same password-hashing work as a real check, so response times do not reveal which emails exist.
            VerifyAgainstDummyHash(password);
            logger.LogInformation("Login failed: no account for the supplied email.");
            return null;
        }

        // ApplicationUser.IsActive controls login. It is unrelated to Customer.Status (blocked customers can still log in).
        if (!user.IsActive)
        {
            VerifyAgainstDummyHash(password);
            logger.LogInformation("Login failed: account {UserId} is inactive.", user.Id);
            return null;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            logger.LogWarning("Login failed: account {UserId} is locked out.", user.Id);
            return null;
        }

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            // Counts towards lockout (IdentityOptions.Lockout), also under parallel attempts.
            await FailedAttemptCounter.RecordAsync(userManager, dbContext, user, logger);
            logger.LogInformation("Login failed: wrong password for account {UserId}.", user.Id);
            return null;
        }

        await userManager.ResetAccessFailedCountAsync(user);

        IList<string> roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1)
        {
            logger.LogError("Login refused: account {UserId} has {RoleCount} roles; exactly one is required.", user.Id, roles.Count);
            return null;
        }

        (string token, DateTimeOffset expiresAt) = tokenService.CreateToken(user, roles[0]);
        return new LoginResult(token, expiresAt, user.Id, roles[0], user.MustChangePassword);
    }

    public async Task LogoutAsync(int userId, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
        if (user is not null)
        {
            // A new security stamp invalidates every token issued before this moment. If it was not saved (for
            // example a concurrent change to the account), the tokens would stay valid, so report a conflict
            // instead of a successful logout.
            IdentityResult result = await userManager.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
            {
                throw new ConflictException("Logout could not be completed because the account was changed at the same time. Try again.");
            }
        }
    }

    private void VerifyAgainstDummyHash(string password)
    {
        ApplicationUser dummy = new();
        string hash = dummyPasswordHash ??= userManager.PasswordHasher.HashPassword(dummy, Guid.NewGuid().ToString("N"));
        userManager.PasswordHasher.VerifyHashedPassword(dummy, hash, password);
    }

    // Shared by all instances: computed once with the configured password hasher.
    private static string? dummyPasswordHash;

    public async Task<SessionState?> GetSessionAsync(int userId, string securityStampHash, CancellationToken cancellationToken)
    {
        var state = await userManager.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.SecurityStamp, u.MustChangePassword })
            .FirstOrDefaultAsync(cancellationToken);

        if (state is null || !state.IsActive)
        {
            return null;
        }

        string expected = JwtTokenService.HashSecurityStamp(state.SecurityStamp);
        bool stampMatches = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(securityStampHash));
        return stampMatches ? new SessionState(state.MustChangePassword) : null;
    }
}
