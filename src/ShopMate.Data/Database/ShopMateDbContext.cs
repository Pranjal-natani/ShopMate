using Microsoft.EntityFrameworkCore;

namespace ShopMate.Data.Database;

/// <summary>
/// The EF Core gateway to the ShopMate database.
/// Each DbSet property added later (Customers, Products, ...) maps to one database table.
/// </summary>
public class ShopMateDbContext : DbContext
{
    // The options (provider = SQL Server, connection string) are not decided here.
    // They are supplied by dependency injection, see DependencyInjection.cs.
    public ShopMateDbContext(DbContextOptions<ShopMateDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> class in this assembly
        // (the Database/Configurations folder), so we never register them one by one.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShopMateDbContext).Assembly);
    }
}
