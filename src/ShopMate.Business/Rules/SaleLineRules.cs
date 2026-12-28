using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Formatting;

namespace ShopMate.Business.Rules;

/// <summary>Rules for the item lines of a credit sale and their total, shared by recording and correcting a sale.</summary>
public static class SaleLineRules
{
    public const int MaxLinesPerSale = 100;
    public const decimal MaxQuantity = 1_000_000m;

    public static void EnsureValidProductList(IReadOnlyCollection<int> productIds)
    {
        if (productIds.Count == 0)
        {
            throw new BusinessException("A sale needs at least one product.");
        }

        if (productIds.Count > MaxLinesPerSale)
        {
            throw new BusinessException($"A sale can contain at most {MaxLinesPerSale} products.");
        }

        if (productIds.Distinct().Count() != productIds.Count)
        {
            throw new BusinessException("Each product may appear only once in a sale; combine the quantities instead.");
        }
    }

    public static void EnsureValidQuantity(int productId, decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new BusinessException($"The quantity for product {productId} must be greater than zero.");
        }

        if (quantity > MaxQuantity)
        {
            throw new BusinessException($"The quantity for product {productId} must not exceed {MaxQuantity}.");
        }

        // Quantities keep at most 3 decimal places: reject more rather than round silently.
        if (decimal.Round(quantity, 3) != quantity)
        {
            throw new BusinessException($"The quantity for product {productId} must have at most 3 decimal places.");
        }
    }

    public static void EnsureQuantityFitsUnit(string productName, MeasurementUnit unit, decimal quantity)
    {
        if (unit is MeasurementUnit.Piece or MeasurementUnit.Packet && quantity != decimal.Truncate(quantity))
        {
            throw new BusinessException(
                $"'{productName}' is sold per {unit.ToString().ToLowerInvariant()}; the quantity must be a whole number.");
        }
    }

    public static void EnsurePositiveLineTotal(string productName, decimal lineTotal)
    {
        if (lineTotal <= 0)
        {
            throw new BusinessException($"The quantity of '{productName}' is too small: its line total rounds to 0.00.");
        }
    }

    public static void EnsureTotalWithinMaximum(decimal total)
    {
        if (total > MoneyRules.MaxAmount)
        {
            throw new BusinessException($"The sale total must not exceed {DisplayFormat.Money(MoneyRules.MaxAmount)}.");
        }
    }
}
