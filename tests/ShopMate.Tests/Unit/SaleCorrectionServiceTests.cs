using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Sales;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class SaleCorrectionServiceTests
{
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IProductRepository> _products = new();
    private readonly Mock<ICreditSaleRepository> _sales = new();
    private readonly Mock<ICreditSaleCorrectionRepository> _corrections = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly SaleCorrectionService _service;
    private readonly Customer _customer = new() { Id = 1, CreditLimit = 10000m, Status = CustomerStatus.Active };
    private readonly Product _rice = new() { Id = 1, Name = "Rice", Unit = MeasurementUnit.Kg, SellingPrice = 100m };
    private readonly Product _oil = new() { Id = 2, Name = "Oil", Unit = MeasurementUnit.Litre, SellingPrice = 200m };
    private readonly Product _soap = new() { Id = 3, Name = "Soap", Unit = MeasurementUnit.Piece, SellingPrice = 30m };
    private readonly CreditSale _sale;
    private CreditSaleCorrection? _saved;

    public SaleCorrectionServiceTests()
    {
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        _service = new SaleCorrectionService(
            _customers.Object, _products.Object, _sales.Object, _corrections.Object, _notifications.Object, _audit.Object, _unitOfWork, clock);

        // Recorded by mistake: 50 kg of rice (5000.00) instead of 5 kg (500.00).
        _sale = new CreditSale(1, TestClock.StartDate.AddDays(-2), 20, DateTime.UtcNow);
        _sale.AddItem(CreditSaleItem.FromProduct(_rice, 50m));
        _customer.Charge(5000m, DateTime.UtcNow);

        _sales.Setup(r => r.GetForCorrectionAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(_sale);
        _customers.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_customer);
        _products.Setup(r => r.GetByIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, CancellationToken _) => new[] { _rice, _oil, _soap }.Where(p => ids.Contains(p.Id)).ToList());
        _corrections.Setup(r => r.Add(It.IsAny<CreditSaleCorrection>())).Callback<CreditSaleCorrection>(c => _saved = c);
    }

    [Fact]
    public async Task Correcting_an_unpaid_sale_lowers_the_total_and_the_customer_balance()
    {
        SaleCorrectionResult result = await CorrectAsync([new CorrectionLine(1, 5m)]);

        Assert.Equal((500m, SaleStatus.Unpaid, 1), (_sale.TotalAmount, _sale.Status, _sale.CorrectionCount));
        Assert.Equal(500m, _customer.OutstandingBalance);
        Assert.Equal((500m, 9500m), (result.OutstandingAfter, result.AvailableCreditAfter));
        CreditSaleItem item = Assert.Single(_sale.Items);
        Assert.Equal(("Rice", 100m, 5m, 500m), (item.ProductName, item.UnitPrice, item.Quantity, item.LineTotal));
        Assert.Equal(TestClock.StartDate.AddDays(5), _sale.DueDate); // unchanged: original sale date + 7

        Assert.NotNull(_saved);
        Assert.Equal(("Typing mistake", 5000m, 500m, 0m, 10), (_saved!.Reason, _saved.PreviousTotal, _saved.NewTotal, _saved.PaidAmount, _saved.CorrectedByUserId));
        Assert.Equal([new SaleItemSnapshot(1, "Rice", MeasurementUnit.Kg, 100m, 50m, 5000m)], SaleItemSnapshot.Deserialize(_saved.PreviousItems));
        Assert.Equal([new SaleItemSnapshot(1, "Rice", MeasurementUnit.Kg, 100m, 5m, 500m)], SaleItemSnapshot.Deserialize(_saved.NewItems));
        _notifications.Verify(n => n.Add(It.Is<Notification>(x => x.Type == NotificationType.SaleCorrected && x.Message.Contains("from 5000.00 to 500.00"))), Times.Once);
        _audit.Verify(a => a.Record(10, "CreditSale.Corrected", "CreditSale", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Existing_lines_keep_their_snapshot_price_even_after_the_catalogue_price_changed()
    {
        _rice.SellingPrice = 150m;
        _rice.Name = "Basmati Rice";

        await CorrectAsync([new CorrectionLine(1, 10m)]);

        CreditSaleItem item = Assert.Single(_sale.Items);
        Assert.Equal(("Rice", 100m, 1000m), (item.ProductName, item.UnitPrice, item.LineTotal));
    }

    [Fact]
    public async Task An_explicit_price_correction_is_applied_and_the_original_price_is_preserved_in_the_history()
    {
        await CorrectAsync([new CorrectionLine(1, 50m, UnitPrice: 10m)]);

        Assert.Equal((10m, 500m), (_sale.Items[0].UnitPrice, _sale.TotalAmount));
        Assert.Equal(100m, SaleItemSnapshot.Deserialize(_saved!.PreviousItems)[0].UnitPrice);
        Assert.Equal(10m, SaleItemSnapshot.Deserialize(_saved.NewItems)[0].UnitPrice);
    }

    [Fact]
    public async Task Added_products_use_the_current_catalogue_price_unless_overridden_and_removed_lines_are_deleted()
    {
        await CorrectAsync([new CorrectionLine(2, 1.5m), new CorrectionLine(3, 2m, UnitPrice: 25m)]);

        Assert.Equal([(2, "Oil", 200m, 300m), (3, "Soap", 25m, 50m)],
            _sale.Items.Select(i => (i.ProductId, i.ProductName, i.UnitPrice, i.LineTotal)));
        Assert.Equal(350m, _sale.TotalAmount);
        _sales.Verify(r => r.RemoveItem(It.Is<CreditSaleItem>(i => i.ProductId == 1)), Times.Once);
    }

    [Fact]
    public async Task A_partially_paid_sale_can_be_corrected_down_to_the_amount_already_paid()
    {
        _sale.ApplyPayment(500m);
        _customer.ApplyPayment(500m, DateTime.UtcNow);

        await CorrectAsync([new CorrectionLine(1, 5m)]);

        Assert.Equal((500m, 500m, SaleStatus.Paid), (_sale.TotalAmount, _sale.PaidAmount, _sale.Status));
        Assert.Equal(0m, _customer.OutstandingBalance);
    }

    [Fact]
    public async Task A_total_below_the_amount_already_paid_is_rejected_without_changes()
    {
        _sale.ApplyPayment(600m);
        _customer.ApplyPayment(600m, DateTime.UtcNow);

        BusinessException error = await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 5m)]));

        Assert.Contains("less than the 600.00 already paid", error.Message, StringComparison.Ordinal);
        AssertUnchanged(5000m, 4400m);
    }

    [Fact]
    public async Task A_fully_paid_sale_cannot_be_corrected()
    {
        _sale.ApplyPayment(5000m);
        _customer.ApplyPayment(5000m, DateTime.UtcNow);

        ConflictException error = await Assert.ThrowsAsync<ConflictException>(() => CorrectAsync([new CorrectionLine(1, 5m)]));

        Assert.Contains("Reverse the payment", error.Message, StringComparison.Ordinal);
        AssertUnchanged(5000m, 0m);
    }

    [Fact]
    public async Task A_stale_correction_count_is_rejected()
    {
        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CorrectAsync(5, 1, "Typing mistake", [new CorrectionLine(1, 5m)], Shopkeeper, CancellationToken.None));
        AssertUnchanged(5000m, 5000m);
    }

    [Fact]
    public async Task An_increase_needs_an_active_customer_and_enough_available_credit()
    {
        _customer.CreditLimit = 5500m; // 500.00 available

        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 56m)])); // +600.00
        AssertUnchanged(5000m, 5000m);

        await CorrectAsync([new CorrectionLine(1, 55m)]); // +500.00: exactly the available credit
        Assert.Equal((5500m, 5500m), (_sale.TotalAmount, _customer.OutstandingBalance));
    }

    [Theory]
    [InlineData(CustomerStatus.Blocked)]
    [InlineData(CustomerStatus.Inactive)]
    public async Task Blocked_or_inactive_customers_can_have_a_sale_reduced_but_not_increased(CustomerStatus status)
    {
        _customer.Status = status;

        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 51m)]));
        AssertUnchanged(5000m, 5000m);

        await CorrectAsync([new CorrectionLine(1, 5m)]);
        Assert.Equal(500m, _customer.OutstandingBalance);
    }

    [Fact]
    public async Task A_deactivated_product_cannot_be_added_but_an_existing_line_of_it_can_still_be_corrected()
    {
        _oil.IsActive = false;
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 5m), new CorrectionLine(2, 1m)]));
        AssertUnchanged(5000m, 5000m);

        _rice.IsActive = false;
        await CorrectAsync([new CorrectionLine(1, 5m)]);
        Assert.Equal(500m, _sale.TotalAmount);
    }

    [Theory]
    [InlineData(1, "0")]
    [InlineData(1, "-2")]
    [InlineData(1, "1.2345")]
    [InlineData(3, "1.5")] // Soap is sold per piece
    public async Task Invalid_quantities_are_rejected(int productId, string quantity)
    {
        decimal value = decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(productId, value)]));
        AssertUnchanged(5000m, 5000m);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.555")]
    public async Task Invalid_price_corrections_are_rejected(string price)
    {
        decimal value = decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 5m, value)]));
        AssertUnchanged(5000m, 5000m);
    }

    [Fact]
    public async Task No_change_empty_items_duplicates_and_missing_reasons_are_rejected()
    {
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 50m)]));
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([]));
        await Assert.ThrowsAsync<BusinessException>(() => CorrectAsync([new CorrectionLine(1, 5m), new CorrectionLine(1, 1m)]));
        await Assert.ThrowsAsync<BusinessException>(() =>
            _service.CorrectAsync(5, 0, "  ", [new CorrectionLine(1, 5m)], Shopkeeper, CancellationToken.None));
        AssertUnchanged(5000m, 5000m);
    }

    [Fact]
    public async Task An_unknown_sale_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.CorrectAsync(99, 0, "Typing mistake", [new CorrectionLine(1, 5m)], Shopkeeper, CancellationToken.None));
    }

    private Task<SaleCorrectionResult> CorrectAsync(IReadOnlyList<CorrectionLine> lines)
    {
        return _service.CorrectAsync(5, _sale.CorrectionCount, "Typing mistake", lines, Shopkeeper, CancellationToken.None);
    }

    private void AssertUnchanged(decimal total, decimal outstanding)
    {
        Assert.Equal((total, outstanding, 0), (_sale.TotalAmount, _customer.OutstandingBalance, _sale.CorrectionCount));
        Assert.Null(_saved);
        Assert.Equal(0, _unitOfWork.SaveCount);
        _notifications.Verify(n => n.Add(It.IsAny<Notification>()), Times.Never);
    }
}
