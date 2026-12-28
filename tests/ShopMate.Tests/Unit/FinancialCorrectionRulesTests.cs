using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Rules;

namespace ShopMate.Tests.Unit;

/// <summary>Entity rules behind sale corrections and payment reversals.</summary>
public class FinancialCorrectionRulesTests
{
    [Fact]
    public void Reverting_a_payment_moves_the_status_back_and_keeps_the_due_date()
    {
        CreditSale sale = new(1, TestClock.StartDate, 1, DateTime.UtcNow) { TotalAmount = 100m };
        sale.ApplyPayment(100m);
        Assert.Equal(SaleStatus.Paid, sale.Status);

        sale.RevertPayment(40m);
        Assert.Equal((60m, SaleStatus.PartiallyPaid), (sale.PaidAmount, sale.Status));

        sale.RevertPayment(60m);
        Assert.Equal((0m, SaleStatus.Unpaid, 100m), (sale.PaidAmount, sale.Status, sale.BalanceDue));
        Assert.Equal(TestClock.StartDate.AddDays(7), sale.DueDate);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("60.01")]
    public void Reverting_more_than_was_paid_is_refused(string amount)
    {
        CreditSale sale = new(1, TestClock.StartDate, 1, DateTime.UtcNow) { TotalAmount = 100m };
        sale.ApplyPayment(60m);

        Assert.Throws<InvalidOperationException>(() => sale.RevertPayment(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(60m, sale.PaidAmount);
    }

    [Fact]
    public void A_correction_recalculates_the_status_from_the_unchanged_paid_amount()
    {
        CreditSale sale = SaleOf(RiceLine(50m)); // 5000.00
        sale.ApplyPayment(200m);

        sale.CorrectItems([RiceLine(5m)]);
        Assert.Equal((500m, 200m, SaleStatus.PartiallyPaid, 1), (sale.TotalAmount, sale.PaidAmount, sale.Status, sale.CorrectionCount));

        sale.CorrectItems([RiceLine(2m)]); // exactly the paid amount: now settled
        Assert.Equal((SaleStatus.Paid, 0m, 2), (sale.Status, sale.BalanceDue, sale.CorrectionCount));
        Assert.Equal(TestClock.StartDate.AddDays(7), sale.DueDate);
    }

    [Fact]
    public void A_correction_below_the_paid_amount_is_refused_and_changes_nothing()
    {
        CreditSale sale = SaleOf(RiceLine(3m)); // 300.00
        sale.ApplyPayment(200m);

        Assert.Throws<InvalidOperationException>(() => sale.CorrectItems([RiceLine(1.999m)])); // 199.90
        Assert.Equal((300m, 3m, 0), (sale.TotalAmount, sale.Items.Single().Quantity, sale.CorrectionCount));
    }

    [Fact]
    public void Invalid_corrected_lines_are_refused_before_any_line_changes()
    {
        CreditSale sale = SaleOf(RiceLine(3m));
        CreditSaleItem inconsistent = RiceLine(1m);
        inconsistent.LineTotal = 999m;

        Assert.Throws<InvalidOperationException>(() => sale.CorrectItems([]));
        Assert.Throws<InvalidOperationException>(() => sale.CorrectItems([RiceLine(1m), RiceLine(2m)]));
        Assert.Throws<InvalidOperationException>(() => sale.CorrectItems([inconsistent]));
        Assert.Equal((300m, 3m, 0), (sale.TotalAmount, sale.Items.Single().Quantity, sale.CorrectionCount));
    }

    [Fact]
    public void A_correction_keeps_existing_lines_adds_new_ones_and_returns_the_removed_ones()
    {
        CreditSale sale = SaleOf(RiceLine(3m), SoapLine(2m)); // 300.00 + 60.00
        CreditSaleItem rice = sale.Items[0];

        IReadOnlyList<CreditSaleItem> removed = sale.CorrectItems([RiceLine(1m), OilLine(1m)]);

        Assert.Same(rice, sale.Items.Single(i => i.ProductId == Rice));
        Assert.Equal(["Rice", "Oil"], sale.Items.Select(i => i.ProductName));
        Assert.Equal(Soap, Assert.Single(removed).ProductId);
        Assert.Equal(300m, sale.TotalAmount); // 100.00 + 200.00
    }

    [Fact]
    public void Items_are_added_only_while_the_sale_is_being_recorded_and_once_per_product()
    {
        CreditSale sale = SaleOf(RiceLine(1m));

        Assert.Throws<InvalidOperationException>(() => sale.AddItem(RiceLine(2m)));
        Assert.Equal(100m, sale.TotalAmount);
        Assert.False(sale.Items is List<CreditSaleItem>);
    }

    [Fact]
    public void A_payment_can_be_reversed_only_once()
    {
        Payment payment = new() { Id = 7, Amount = 50m };
        DateTime at = new(2026, 12, 20, 7, 0, 0, DateTimeKind.Utc);

        payment.Reverse(10, at, "Wrong amount");
        Assert.True(payment.IsReversed);
        Assert.Equal((at, 10, "Wrong amount"), (payment.ReversedAt!.Value, payment.ReversedByUserId!.Value, payment.ReversalReason!));

        Assert.Throws<InvalidOperationException>(() => payment.Reverse(11, at.AddMinutes(1), "Again"));
        Assert.Equal(10, payment.ReversedByUserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_reason_is_required(string? reason)
    {
        Assert.Throws<BusinessException>(() => ReasonRules.Require(reason, 500));
    }

    [Fact]
    public void Reasons_are_trimmed_and_limited_in_length()
    {
        Assert.Equal("Typo", ReasonRules.Require("  Typo  ", 500));
        Assert.Equal(new string('x', 500), ReasonRules.Require(new string('x', 500), 500));
        Assert.Throws<BusinessException>(() => ReasonRules.Require(new string('x', 501), 500));
    }

    [Fact]
    public void Item_snapshots_round_trip_through_json_with_every_field()
    {
        SaleItemSnapshot[] items =
        [
            new(3, "Toor Dal", MeasurementUnit.Kg, 140m, 1.255m, 175.70m),
            new(4, "Soap", MeasurementUnit.Piece, 30m, 2m, 60m)
        ];

        string json = SaleItemSnapshot.Serialize(items);

        Assert.Contains("\"productName\":\"Toor Dal\"", json, StringComparison.Ordinal);
        Assert.Contains("\"unit\":\"Kg\"", json, StringComparison.Ordinal);
        Assert.Equal(items, SaleItemSnapshot.Deserialize(json));
    }

    private const int Rice = 1;
    private const int Soap = 2;
    private const int Oil = 3;

    private static CreditSale SaleOf(params CreditSaleItem[] items)
    {
        CreditSale sale = new(1, TestClock.StartDate, 1, DateTime.UtcNow);
        foreach (CreditSaleItem item in items)
        {
            sale.AddItem(item);
        }

        return sale;
    }

    private static CreditSaleItem RiceLine(decimal kg) => Line(Rice, "Rice", MeasurementUnit.Kg, 100m, kg);

    private static CreditSaleItem SoapLine(decimal pieces) => Line(Soap, "Soap", MeasurementUnit.Piece, 30m, pieces);

    private static CreditSaleItem OilLine(decimal litres) => Line(Oil, "Oil", MeasurementUnit.Litre, 200m, litres);

    private static CreditSaleItem Line(int productId, string name, MeasurementUnit unit, decimal unitPrice, decimal quantity)
    {
        return CreditSaleItem.FromProduct(new Product { Id = productId, Name = name, Unit = unit, SellingPrice = unitPrice }, quantity);
    }
}