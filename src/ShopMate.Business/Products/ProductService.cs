using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;

namespace ShopMate.Business.Products;

/// <summary>
/// Product catalogue used only to select items for credit sales. No inventory or stock.
/// </summary>
public sealed class ProductService(
    IProductRepository products,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    private const string EntityType = nameof(Product);
    private const string DuplicateNameMessage = "An active product with this name already exists.";

    public async Task<Product> CreateAsync(
        string name, MeasurementUnit unit, decimal sellingPrice, Caller caller, CancellationToken cancellationToken)
    {
        string validName = NormalizeName(name);
        EnsureValidUnit(unit);
        MoneyRules.EnsureValid(sellingPrice, "Selling price", allowZero: false);
        await EnsureNameAvailableAsync(validName, excludeProductId: null, cancellationToken);

        Product product = new()
        {
            Name = validName,
            Unit = unit,
            SellingPrice = sellingPrice,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            products.Add(product);
            await SaveAsync(ct);

            auditTrail.Record(caller.UserId, "Product.Created", EntityType, Id(product),
                new { product.Name, Unit = product.Unit.ToString(), product.SellingPrice });
            await SaveAsync(ct);
            return product;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<Product>> ListActiveAsync(string? nameFilter, CancellationToken cancellationToken)
    {
        string? trimmed = string.IsNullOrWhiteSpace(nameFilter) ? null : nameFilter.Trim();
        return products.ListActiveAsync(trimmed, cancellationToken);
    }

    public async Task<Product> GetAsync(int productId, CancellationToken cancellationToken)
    {
        return await products.GetByIdAsync(productId, cancellationToken)
            ?? throw new NotFoundException($"Product {productId} was not found.");
    }

    /// <summary>
    /// Changes name, unit or price. Earlier sales are unaffected because sale items keep their own copy
    /// of the name, unit and price.
    /// </summary>
    public async Task<Product> UpdateAsync(
        int productId, string name, MeasurementUnit unit, decimal sellingPrice, Caller caller, CancellationToken cancellationToken)
    {
        string validName = NormalizeName(name);
        EnsureValidUnit(unit);
        MoneyRules.EnsureValid(sellingPrice, "Selling price", allowZero: false);
        Product product = await GetAsync(productId, cancellationToken);
        if (product.IsActive)
        {
            await EnsureNameAvailableAsync(validName, product.Id, cancellationToken);
        }

        var before = new { product.Name, Unit = product.Unit.ToString(), product.SellingPrice };
        product.Name = validName;
        product.Unit = unit;
        product.SellingPrice = sellingPrice;
        product.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        auditTrail.Record(caller.UserId, "Product.Updated", EntityType, Id(product),
            new { Before = before, After = new { product.Name, Unit = product.Unit.ToString(), product.SellingPrice } });
        await SaveAsync(cancellationToken);
        return product;
    }

    /// <summary>Removes the product from new sales. Historical sales keep their records. Idempotent.</summary>
    public async Task<Product> DeactivateAsync(int productId, Caller caller, CancellationToken cancellationToken)
    {
        Product product = await GetAsync(productId, cancellationToken);
        if (!product.IsActive)
        {
            return product;
        }

        product.IsActive = false;
        product.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        auditTrail.Record(caller.UserId, "Product.Deactivated", EntityType, Id(product));
        await SaveAsync(cancellationToken);
        return product;
    }

    private async Task EnsureNameAvailableAsync(string name, int? excludeProductId, CancellationToken cancellationToken)
    {
        if (await products.ActiveNameExistsAsync(name, excludeProductId, cancellationToken))
        {
            throw new BusinessException(DuplicateNameMessage);
        }
    }

    /// <summary>The pre-check above covers normal use; the unique index catches two simultaneous requests.</summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateValueException exception)
        {
            // The active-name index is the only unique rule a product save can break.
            throw new BusinessException(DuplicateNameMessage, exception);
        }
    }

    private static void EnsureValidUnit(MeasurementUnit unit)
    {
        if (!Enum.IsDefined(unit))
        {
            throw new BusinessException("Unknown unit of measurement.");
        }
    }

    private static string NormalizeName(string name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > 100)
        {
            throw new BusinessException("Product name is required and must be at most 100 characters.");
        }

        return trimmed;
    }

    private static string Id(Product product)
    {
        return product.Id.ToString(CultureInfo.InvariantCulture);
    }
}
