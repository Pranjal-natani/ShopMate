using System.Text.RegularExpressions;

using ShopMate.Business.Exceptions;

namespace ShopMate.Business.Rules;

/// <summary>Contact-number rule shared by customers and the shop.</summary>
public static partial class PhoneRules
{
    /// <summary>A stored phone number has at most 15 characters, including a leading '+'.</summary>
    public const int MaxLength = 15;

    /// <summary>Removes spaces and dashes; accepts 10 to 15 digits, or '+' followed by 10 to 14 digits.</summary>
    public static string Normalize(string phone)
    {
        string compact = SeparatorPattern().Replace(phone ?? string.Empty, string.Empty);
        if (!PhonePattern().IsMatch(compact) || compact.Length > MaxLength)
        {
            throw new BusinessException("Phone must contain 10 to 15 digits, or '+' followed by 10 to 14 digits.");
        }

        return compact;
    }

    [GeneratedRegex(@"[\s\-]")]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"^\+?[0-9]{10,15}$")]
    private static partial Regex PhonePattern();
}
