using ShopMate.Business.Entities;

namespace ShopMate.Tests.Unit;

/// <summary>The guards on Customer.OutstandingBalance: it changes only through these methods and never goes negative.</summary>
public class CustomerBalanceRulesTests
{
    private static readonly DateTime ChangedAt = new(2026, 12, 20, 7, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Sales_payments_reversals_and_corrections_move_the_balance_and_stamp_the_change()
    {
        Customer customer = new() { Id = 1, CreditLimit = 1000m };

        customer.Charge(300m, ChangedAt);
        customer.ApplyPayment(100m, ChangedAt);
        customer.RevertPayment(40m, ChangedAt);
        customer.ApplySaleCorrection(-50m, ChangedAt);

        Assert.Equal(190m, customer.OutstandingBalance); // 300 - 100 + 40 - 50
        Assert.Equal(810m, customer.AvailableCredit);
        Assert.Equal(ChangedAt, customer.UpdatedAt);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Charges_and_reverted_payments_must_be_positive(string amount)
    {
        Customer customer = new() { Id = 1, OutstandingBalance = 100m };
        decimal value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Throws<InvalidOperationException>(() => customer.Charge(value, ChangedAt));
        Assert.Throws<InvalidOperationException>(() => customer.RevertPayment(value, ChangedAt));
        Assert.Equal(100m, customer.OutstandingBalance);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("100.01")]
    public void A_payment_must_be_positive_and_at_most_the_outstanding_balance(string amount)
    {
        Customer customer = new() { Id = 1, OutstandingBalance = 100m };

        Assert.Throws<InvalidOperationException>(() =>
            customer.ApplyPayment(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), ChangedAt));
        Assert.Equal(100m, customer.OutstandingBalance);
        Assert.Null(customer.UpdatedAt);
    }

    [Fact]
    public void A_correction_cannot_make_the_balance_negative_but_a_zero_difference_still_touches_the_row()
    {
        Customer customer = new() { Id = 1, OutstandingBalance = 100m };

        Assert.Throws<InvalidOperationException>(() => customer.ApplySaleCorrection(-100.01m, ChangedAt));
        Assert.Null(customer.UpdatedAt);

        customer.ApplySaleCorrection(0m, ChangedAt);
        Assert.Equal((100m, ChangedAt), (customer.OutstandingBalance, customer.UpdatedAt!.Value));
    }
}
