using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using ShopMate.Business.Rules;

namespace ShopMate.Data.Database.Configurations;

/// <summary>Mandatory idempotency columns shared by CreditSales and Payments.</summary>
internal static class IdempotencyConfiguration
{
    public const string KeyCollation = "Latin1_General_100_BIN2";

    public static void Configure<TEntity>(
        EntityTypeBuilder<TEntity> builder,
        string table,
        Expression<Func<TEntity, string>> key,
        Expression<Func<TEntity, string>> requestHash)
        where TEntity : class
    {
        // Binary collation: keys are compared exactly (case-sensitive), as in the application. Under the default
        // case-insensitive collation "ABC" and "abc" would be treated as the same key.
        builder.Property(key).HasMaxLength(IdempotencyRules.MaxKeyLength).IsUnicode(false).IsRequired()
            .UseCollation(KeyCollation);
        builder.Property(requestHash).HasMaxLength(IdempotencyRules.FingerprintLength).IsUnicode(false).IsFixedLength().IsRequired();

        // Every sale/payment carries a non-empty key and a full SHA-256 fingerprint (64 hex characters),
        // even when rows are written directly in SQL.
        builder.ToTable(t => t.HasCheckConstraint(
            $"CK_{table}_Idempotency",
            $"LEN([IdempotencyKey]) > 0 AND LEN([IdempotencyRequestHash]) = {IdempotencyRules.FingerprintLength}"));

        // One record per key.
        builder.HasIndex(((MemberExpression)key.Body).Member.Name)
            .IsUnique()
            .HasDatabaseName($"UX_{table}_IdempotencyKey");
    }
}
