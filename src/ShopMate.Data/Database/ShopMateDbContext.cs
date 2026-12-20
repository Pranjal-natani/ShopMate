using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database;

/// <summary>
/// The EF Core gateway to the ShopMate database, including the ASP.NET Core Identity tables (integer keys).
/// </summary>
public class ShopMateDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>
{
    // The options (provider = SQL Server, connection string) are not decided here.
    // They are supplied by dependency injection, see DependencyInjection.cs.
    public ShopMateDbContext(DbContextOptions<ShopMateDbContext> options)
        : base(options)
    {
    }

    public DbSet<Shop> Shops => Set<Shop>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<CreditSale> CreditSales => Set<CreditSale>();

    public DbSet<CreditSaleItem> CreditSaleItems => Set<CreditSaleItem>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money: decimal(18,2) by default. CreditSaleItem.Quantity overrides this with decimal(18,3).
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);

        // Enums are stored as readable strings, for example 'PartiallyPaid'.
        configurationBuilder.Properties<CustomerStatus>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<MeasurementUnit>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<SaleStatus>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<NotificationType>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Creates the Identity tables (AspNetUsers, AspNetRoles, ...).
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> class in this assembly
        // (the Database/Configurations folder), so we never register them one by one.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShopMateDbContext).Assembly);

        // Financial history must be retained, so no ShopMate relationship cascades deletes
        // (SQL: ON DELETE NO ACTION). Identity's own tables keep their default behaviour.
        IEnumerable<IMutableForeignKey> shopMateForeignKeys = modelBuilder.Model
            .GetEntityTypes()
            .Where(static t => t.ClrType.Namespace?.StartsWith("Microsoft.AspNetCore.Identity", StringComparison.Ordinal) != true)
            .SelectMany(static t => t.GetForeignKeys());

        foreach (IMutableForeignKey foreignKey in shopMateForeignKeys)
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
