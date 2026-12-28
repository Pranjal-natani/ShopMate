using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Sales;

namespace ShopMate.Business.Rules;

/// <summary>
/// Idempotency keys for credit sales and payments. The key is stored with the record together with a fingerprint
/// (SHA-256) of the normalized request, so a retry with the same key returns the original record and a reuse of
/// the key for a different request is refused.
/// </summary>
public static partial class IdempotencyRules
{
    public const int MaxKeyLength = 100;
    public const int FingerprintLength = 64;

    public const string KeyReusedMessage =
        "This Idempotency-Key was already used for a different request. Use a new key for a new transaction.";

    /// <summary>
    /// Every credit sale and payment must carry a key: 1 to 100 characters from A-Z a-z 0-9 . _ : - (for example a
    /// new UUID per intended transaction). A missing or invalid key is rejected before anything is read or written.
    /// </summary>
    public static string Require(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new BusinessException(
                "The Idempotency-Key header is required. Send a new unique value (for example a UUID) for each sale or payment.");
        }

        if (!KeyPattern().IsMatch(key))
        {
            throw new BusinessException(
                $"Idempotency-Key must be 1 to {MaxKeyLength} characters using letters, digits, '.', '_', ':' or '-'.");
        }

        return key;
    }

    /// <summary>
    /// Fingerprint of a sale request. Includes the caller, so another user cannot replay someone else's key.
    /// Item order and trailing zeros in quantities do not change it.
    /// </summary>
    public static string ForSale(int userId, int customerId, IEnumerable<SaleLine> lines)
    {
        string items = string.Join(";", lines
            .OrderBy(l => l.ProductId)
            .Select(l => $"{l.ProductId.ToString(CultureInfo.InvariantCulture)}:{Number(l.Quantity)}"));
        return Hash($"sale|v1|user={userId.ToString(CultureInfo.InvariantCulture)}|customer={customerId.ToString(CultureInfo.InvariantCulture)}|items={items}");
    }

    /// <summary>Fingerprint of a payment request (the payment date as sent; an omitted date stays omitted).</summary>
    public static string ForPayment(int userId, int customerId, decimal amount, PaymentMethod method, DateOnly? paymentDate)
    {
        string date = paymentDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-";
        return Hash($"payment|v1|user={userId.ToString(CultureInfo.InvariantCulture)}|customer={customerId.ToString(CultureInfo.InvariantCulture)}|amount={Number(amount)}|method={method}|date={date}");
    }

    private static string Number(decimal value)
    {
        // "0.#..." drops trailing zeros: 2, 2.0 and 2.000 give the same text.
        return value.ToString("0.############################", CultureInfo.InvariantCulture);
    }

    private static string Hash(string canonical)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    // \z (not $): "$" would also accept a trailing newline.
    [GeneratedRegex(@"^[A-Za-z0-9._:\-]{1,100}\z")]
    private static partial Regex KeyPattern();
}
