using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Rules;
using ShopMate.Business.Sales;

namespace ShopMate.Tests.Unit;

public class IdempotencyRulesTests
{
    [Theory]
    [InlineData("3f2b8c1e-7d4a-4f8e-9b2a-1c6d5e4f3a2b")]
    [InlineData("sale:2026-12-20.001_A")]
    [InlineData("k")]
    public void Valid_keys_are_accepted(string key)
    {
        Assert.Equal(key, IdempotencyRules.Require(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_keys_are_rejected(string? key)
    {
        BusinessException error = Assert.Throws<BusinessException>(() => IdempotencyRules.Require(key));
        Assert.Contains("Idempotency-Key header is required", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("ünïcode")]
    [InlineData("trailing-newline\n")]
    [InlineData("\nleading-newline")]
    public void Invalid_keys_are_rejected(string key)
    {
        Assert.Throws<BusinessException>(() => IdempotencyRules.Require(key));
        Assert.Throws<BusinessException>(() => IdempotencyRules.Require(new string('a', IdempotencyRules.MaxKeyLength + 1)));
    }

    [Fact]
    public void Sale_fingerprint_ignores_item_order_and_trailing_zeros_but_not_content()
    {
        string a = IdempotencyRules.ForSale(5, 1, [new SaleLine(10, 2m), new SaleLine(11, 1.5m)]);
        string reordered = IdempotencyRules.ForSale(5, 1, [new SaleLine(11, 1.500m), new SaleLine(10, 2.000m)]);

        Assert.Equal(a, reordered);
        Assert.Equal(IdempotencyRules.FingerprintLength, a.Length);
        Assert.NotEqual(a, IdempotencyRules.ForSale(5, 1, [new SaleLine(10, 3m), new SaleLine(11, 1.5m)]));  // quantity
        Assert.NotEqual(a, IdempotencyRules.ForSale(5, 2, [new SaleLine(10, 2m), new SaleLine(11, 1.5m)]));  // customer
        Assert.NotEqual(a, IdempotencyRules.ForSale(6, 1, [new SaleLine(10, 2m), new SaleLine(11, 1.5m)]));  // caller
        Assert.NotEqual(a, IdempotencyRules.ForSale(5, 1, [new SaleLine(10, 2m)]));                          // items
    }

    [Fact]
    public void Payment_fingerprint_covers_amount_method_date_customer_and_caller()
    {
        DateOnly date = new(2026, 12, 10);
        string a = IdempotencyRules.ForPayment(5, 1, 100m, PaymentMethod.Upi, date);

        Assert.Equal(a, IdempotencyRules.ForPayment(5, 1, 100.00m, PaymentMethod.Upi, date));
        Assert.NotEqual(a, IdempotencyRules.ForPayment(5, 1, 100.01m, PaymentMethod.Upi, date));
        Assert.NotEqual(a, IdempotencyRules.ForPayment(5, 1, 100m, PaymentMethod.Cash, date));
        Assert.NotEqual(a, IdempotencyRules.ForPayment(5, 1, 100m, PaymentMethod.Upi, null));
        Assert.NotEqual(a, IdempotencyRules.ForPayment(5, 2, 100m, PaymentMethod.Upi, date));
        Assert.NotEqual(a, IdempotencyRules.ForPayment(6, 1, 100m, PaymentMethod.Upi, date));
    }
}
