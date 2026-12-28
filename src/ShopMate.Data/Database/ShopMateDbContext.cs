using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database;

public class ShopMateDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>
{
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

    public DbSet<CreditLimitHistory> CreditLimitHistory => Set<CreditLimitHistory>();

    public DbSet<CreditSaleCorrection> CreditSaleCorrections => Set<CreditSaleCorrection>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money: decimal(18,2) by default. CreditSaleItem.Quantity overrides this with decimal(18,3).
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);

        // Every DateTime column holds UTC. SQL Server's datetime2 has no time zone, so values are read back as
        // DateTimeKind.Utc and serialized with a "Z" suffix.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

        configurationBuilder.Properties<CustomerStatus>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<MeasurementUnit>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<SaleStatus>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
        configurationBuilder.Properties<NotificationType>().HaveConversion<string>().HaveMaxLength(20).AreUnicode(false);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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
