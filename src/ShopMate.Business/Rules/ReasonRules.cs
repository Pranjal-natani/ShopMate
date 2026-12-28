using ShopMate.Business.Exceptions;

namespace ShopMate.Business.Rules;

/// <summary>The mandatory reason for a financial correction (sale correction or payment reversal).</summary>
public static class ReasonRules
{
    public static string Require(string? reason, int maxLength)
    {
        string trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new BusinessException("A reason is required.");
        }

        if (trimmed.Length > maxLength)
        {
            throw new BusinessException($"The reason must not exceed {maxLength} characters.");
        }

        return trimmed;
    }
}
