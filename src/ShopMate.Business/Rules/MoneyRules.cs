using ShopMate.Business.Exceptions;

namespace ShopMate.Business.Rules;

/// <summary>Validation shared by every monetary amount. Money has at most 2 decimal places.</summary>
public static class MoneyRules
{
    /// <summary>Upper bound for any single amount. Keeps sums far below the largest amount that can be stored.</summary>
    public const decimal MaxAmount = 9_999_999_999.99m;

    /// <summary>
    /// Rejects amounts with more than 2 decimal places instead of letting storage round them silently.
    /// </summary>
    public static void EnsureValid(decimal amount, string fieldName, bool allowZero)
    {
        if (allowZero ? amount < 0 : amount <= 0)
        {
            throw new BusinessException(allowZero
                ? $"{fieldName} must be zero or more."
                : $"{fieldName} must be greater than zero.");
        }

        if (amount > MaxAmount)
        {
            throw new BusinessException($"{fieldName} must not exceed {MaxAmount:0.00}.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new BusinessException($"{fieldName} must have at most 2 decimal places.");
        }
    }
}
