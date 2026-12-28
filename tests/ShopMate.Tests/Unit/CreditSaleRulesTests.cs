using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class CreditSaleRulesTests
{
    [Fact]
    public void Due_date_is_always_seven_calendar_days_after_the_sale_date()
    {
        Assert.Equal(new DateOnly(2026, 12, 27), new CreditSale(1, new DateOnly(2026, 12, 20), 1, DateTime.UtcNow).DueDate);
        Assert.Equal(new DateOnly(2027, 1, 4), new CreditSale(1, new DateOnly(2026, 12, 28), 1, DateTime.UtcNow).DueDate);
        Assert.Equal(new DateOnly(2028, 3, 5), new CreditSale(1, new DateOnly(2028, 2, 27), 1, DateTime.UtcNow).DueDate); // leap year
    }

    [Fact]
    public void Payments_move_the_status_from_unpaid_to_partially_paid_to_paid()
    {
        CreditSale sale = new(1, new DateOnly(2026, 12, 20), 1, DateTime.UtcNow) { TotalAmount = 100m };
        Assert.Equal(SaleStatus.Unpaid, sale.Status);

        sale.ApplyPayment(40m);
        Assert.Equal((SaleStatus.PartiallyPaid, 40m, 60m), (sale.Status, sale.PaidAmount, sale.BalanceDue));

        sale.ApplyPayment(60m);
        Assert.Equal((SaleStatus.Paid, 100m, 0m), (sale.Status, sale.PaidAmount, sale.BalanceDue));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("100.01")]
    public void Over_or_non_positive_allocations_are_refused(string amount)
    {
        CreditSale sale = new(1, new DateOnly(2026, 12, 20), 1, DateTime.UtcNow) { TotalAmount = 100m };

        Assert.Throws<InvalidOperationException>(() => sale.ApplyPayment(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(0m, sale.PaidAmount);
    }

    [Fact]
    public void Sale_is_overdue_only_after_the_due_date_and_only_while_unpaid()
    {
        CreditSale sale = new(1, new DateOnly(2026, 12, 20), 1, DateTime.UtcNow) { TotalAmount = 100m };

        Assert.False(sale.IsOverdueOn(new DateOnly(2026, 12, 27))); // due date itself
        Assert.True(sale.IsOverdueOn(new DateOnly(2026, 12, 28)));
        sale.ApplyPayment(100m);
        Assert.False(sale.IsOverdueOn(new DateOnly(2027, 1, 31)));
    }

    [Fact]
    public void Item_snapshot_copies_product_details_and_rounds_the_line_total()
    {
        Product product = new() { Id = 5, Name = "Dal", Unit = MeasurementUnit.Kg, SellingPrice = 99.99m };

        CreditSaleItem item = CreditSaleItem.FromProduct(product, 1.255m);

        Assert.Equal((5, "Dal", MeasurementUnit.Kg, 99.99m, 1.255m), (item.ProductId, item.ProductName, item.Unit, item.UnitPrice, item.Quantity));
        Assert.Equal(125.49m, item.LineTotal); // 125.48745 -> 125.49
    }

    [Fact]
    public void Shop_clock_uses_the_shop_time_zone_not_utc()
    {
        TestClock time = new() { Now = new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero) }; // 01:30 on the 21st in India
        ShopClock clock = new(time, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));

        Assert.Equal(new DateOnly(2026, 12, 21), clock.Today);
        Assert.Equal(new DateTime(2026, 12, 20, 20, 0, 0, DateTimeKind.Utc), clock.UtcNow);
    }
}
