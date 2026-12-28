using System.Data.Common;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ShopMate.Business.Auth;
using ShopMate.Data.Database;

namespace ShopMate.Data.Identity;

public static class IdentityInitializer
{
    /// <summary>
    /// Runs once at startup. Creates the four roles if missing and, only when no Admin exists yet,
    /// creates the Admin account from the AdminBootstrap configuration. Existing accounts are never changed.
    /// </summary>
    public static async Task InitializeIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using IServiceScope scope = services.CreateScope();
        IServiceProvider provider = scope.ServiceProvider;
        ILogger logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentityInitializer).FullName!);

        try
        {
            await EnsureRolesAsync(provider.GetRequiredService<RoleManager<IdentityRole<int>>>());
            await EnsureAdminAsync(provider, logger, cancellationToken);
        }
        catch (DbException exception)
        {
            // Database unreachable: keep the application running so /health can report "Unhealthy".
            logger.LogError(exception, "Identity initialization skipped because the database is unavailable.");
        }
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole<int>> roleManager)
    {
        foreach (string role in UserRoles.All)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            IdentityResult result = await roleManager.CreateAsync(new IdentityRole<int>(role));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Could not create role '{role}': {string.Join(" ", result.Errors.Select(e => e.Description))}");
            }
        }
    }

    private static async Task EnsureAdminAsync(IServiceProvider provider, ILogger logger, CancellationToken cancellationToken)
    {
        UserManager<ApplicationUser> userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await userManager.GetUsersInRoleAsync(UserRoles.Admin)).Count > 0)
        {
            return;
        }

        AdminBootstrapOptions options = provider.GetRequiredService<IOptions<AdminBootstrapOptions>>().Value;
        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning(
                "No Admin account exists. Set AdminBootstrap:Email and AdminBootstrap:Password in User Secrets " +
                "or environment variables and restart to create it.");
            return;
        }

        string email = options.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new InvalidOperationException("AdminBootstrap:Email belongs to an existing non-Admin account.");
        }

        ApplicationUser admin = new()
        {
            UserName = email,
            Email = email,
            FullName = options.FullName.Trim(),
            IsActive = true,
            CreatedAt = provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime
        };

        ShopMateDbContext dbContext = provider.GetRequiredService<ShopMateDbContext>();
        await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        IdentityResult created = await userManager.CreateAsync(admin, options.Password);
        if (!created.Succeeded)
        {
            // Identity error descriptions never contain the password itself.
            throw new InvalidOperationException(
                "Admin bootstrap failed: " + string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        IdentityResult roleAdded = await userManager.AddToRoleAsync(admin, UserRoles.Admin);
        if (!roleAdded.Succeeded)
        {
            throw new InvalidOperationException(
                "Admin bootstrap failed: " + string.Join(" ", roleAdded.Errors.Select(e => e.Description)));
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Admin account {UserId} created from the AdminBootstrap configuration.", admin.Id);
    }
}
