using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopMate.Data.Database;

namespace ShopMate.Data;

public static class DependencyInjection
{
    private const string ConnectionStringName = "DefaultConnection";

    /// <summary>
    /// Registers everything the Data project provides. Called once from Program.cs in ShopMate.Server.
    /// </summary>
    public static IServiceCollection AddDataServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is missing. " +
                "Set it in appsettings.Development.json, user-secrets, or the " +
                "ConnectionStrings__DefaultConnection environment variable.");

        // AddDbContext registers ShopMateDbContext with a scoped lifetime:
        // one instance per HTTP request, disposed automatically when the request ends.
        services.AddDbContext<ShopMateDbContext>(options =>
            options.UseSqlServer(connectionString));

        // Health check "database": tries to open a connection through ShopMateDbContext.
        // It reports only Healthy or Unhealthy; error details go to the log, not to the caller.
        services.AddHealthChecks()
            .AddDbContextCheck<ShopMateDbContext>(name: "database");

        return services;
    }
}
