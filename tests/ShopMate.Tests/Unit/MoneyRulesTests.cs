using ShopMate.Business.Exceptions;
using ShopMate.Business.Rules;

namespace ShopMate.Tests.Unit;

public class MoneyRulesTests
{
    [Theory]
    [InlineData("0", true)]
    [InlineData("0.01", false)]
    [InlineData("5000", true)]
    [InlineData("65.50", false)]
    [InlineData("9999999999.99", false)]
    public void Valid_amounts_pass(string amount, bool allowZero)
    {
        MoneyRules.EnsureValid(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "Amount", allowZero);
    }

    [Theory]
    [InlineData("-0.01", true)]
    [InlineData("0", false)]
    [InlineData("-5", false)]
    [InlineData("10.555", true)]
    [InlineData("0.001", false)]
    [InlineData("10000000000.00", true)]
    public void Invalid_amounts_are_rejected(string amount, bool allowZero)
    {
        Assert.Throws<BusinessException>(() =>
            MoneyRules.EnsureValid(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "Amount", allowZero));
    }
}
