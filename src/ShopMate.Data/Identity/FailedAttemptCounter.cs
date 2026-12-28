using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ShopMate.Data.Database;

namespace ShopMate.Data.Identity;

/// <summary>
/// Counts a failed password attempt towards lockout. Identity saves the counter with an optimistic concurrency check
/// (ConcurrencyStamp), so parallel wrong-password attempts on one account can fail to save; such an attempt is
/// counted again on the freshly loaded account instead of being lost (which would allow more than 5 guesses).
/// </summary>
internal static class FailedAttemptCounter
{
    private const int MaxAttempts = 5;

    public static async Task RecordAsync(
        UserManager<ApplicationUser> userManager, ShopMateDbContext dbContext, ApplicationUser user, ILogger logger)
    {
        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            IdentityResult result = await userManager.AccessFailedAsync(user);
            if (result.Succeeded)
            {
                return;
            }

            await dbContext.Entry(user).ReloadAsync();
        }

        logger.LogWarning("Failed login attempt for account {UserId} could not be counted (concurrent updates).", user.Id);
    }
}
