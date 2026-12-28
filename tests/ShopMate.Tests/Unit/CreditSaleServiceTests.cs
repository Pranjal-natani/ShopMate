using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Sales;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class CreditSaleServiceTests
{
    private static readonly Caller Staff = new(20, UserRoles.Staff);

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IProductRepository> _products = new();
    private readonly Mock<ICreditSaleRepository> _sales = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly CreditSaleService _service;
    private readonly Customer _customer = new() { Id = 1, Name = "Amit", CreditLimit = 500m, OutstandingBalance = 100m, Status = CustomerStatus.Active };

    public CreditSaleServiceTests()
    {
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        _service = new CreditSaleService(
            _customers.Object, _products.Object, _sales.Object, _notifications.Object, _audit.Object, _unitOfWork, clock);
        _customers.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_customer);
        Products(
            new Product { Id = 10, Name = "Rice", Unit = MeasurementUnit.Kg, SellingPrice = 65m, IsActive = true },
            new Product { Id = 11, Name = "Soap", Unit = MeasurementUnit.Piece, SellingPrice = 30m, IsActive = true },
            new Product { Id = 12, Name = "Old", Unit = MeasurementUnit.Kg, SellingPrice = 5m, IsActive = false },
            new Product { Id = 13, Name = "Salt", Unit = MeasurementUnit.Kg, SellingPrice = 1m, IsActive = true });
    }

    [Fact]
    public async Task Records_sale_with_snapshots_totals_due_date_balance_notification_and_audit()
    {
        CreditSale sale = await RecordSaleAsync(1, [new SaleLine(10, 1.5m), new SaleLine(11, 2m)]);

        Assert.Equal(157.50m, sale.TotalAmount);              // 97.50 + 60.00
        Assert.Equal(TestClock.StartDate, sale.SaleDate);
        Assert.Equal(TestClock.StartDate.AddDays(7), sale.DueDate);
        Assert.Equal(SaleStatus.Unpaid, sale.Status);
        Assert.Equal(Staff.UserId, sale.CreatedByUserId);
        Assert.Equal(257.50m, _customer.OutstandingBalance);
        Assert.Equal(242.50m, _customer.AvailableCredit);
        Assert.Equal(["Rice", "Soap"], sale.Items.Select(i => i.ProductName));
        _sales.Verify(r => r.Add(sale), Times.Once);
        _notifications.Verify(n => n.Add(It.Is<Notification>(x => x.Type == NotificationType.SaleRecorded && x.CustomerId == 1)), Times.Once);
        _audit.Verify(a => a.Record(Staff.UserId, "CreditSale.Created", "CreditSale", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Sale_exactly_equal_to_available_credit_is_allowed()
    {
        _customer.Charge(340m, DateTime.UtcNow); // 440.00 outstanding: available 60

        CreditSale sale = await RecordSaleAsync(1, [new SaleLine(11, 2m)]);

        Assert.Equal(0m, _customer.AvailableCredit);
        Assert.Equal(60m, sale.TotalAmount);
    }

    [Fact]
    public async Task Sale_above_available_credit_is_rejected_without_changes()
    {
        _customer.Charge(350m, DateTime.UtcNow); // 450.00 outstanding: available 50

        BusinessException error = await Assert.ThrowsAsync<BusinessException>(() =>
            RecordSaleAsync(1, [new SaleLine(11, 2m)]));

        Assert.Contains("exceeds the customer's available credit of 50.00", error.Message, StringComparison.Ordinal);
        AssertNothingRecorded(450m);
    }

    [Fact]
    public async Task Negative_available_credit_rejects_any_sale()
    {
        _customer.CreditLimit = 50m; // limit lowered below outstanding 100

        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(10, 0.01m)]));
        AssertNothingRecorded(100m);
    }

    [Theory]
    [InlineData(CustomerStatus.Blocked)]
    [InlineData(CustomerStatus.Inactive)]
    public async Task Blocked_or_inactive_customers_cannot_buy(CustomerStatus status)
    {
        _customer.Status = status;

        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(10, 1m)]));
        AssertNothingRecorded(100m);
    }

    [Fact]
    public async Task A_server_clock_behind_the_customers_registration_records_no_sale()
    {
        // Registered at 21 Dec 00:30 in the shop's time zone, while the clock says 20 Dec.
        _customer.CreatedAt = new DateTime(2026, 12, 20, 19, 0, 0, DateTimeKind.Utc);

        BusinessException error = await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(10, 1m)]));

        Assert.Contains("Check the server's date and time", error.Message, StringComparison.Ordinal);
        AssertNothingRecorded(100m);
    }

    [Fact]
    public async Task A_sale_on_the_registration_day_is_allowed()
    {
        _customer.CreatedAt = new DateTime(2026, 12, 19, 19, 0, 0, DateTimeKind.Utc); // 20 Dec 00:30 in the shop

        Assert.Equal(TestClock.StartDate, (await RecordSaleAsync(1, [new SaleLine(10, 1m)])).SaleDate);
    }

    [Fact]
    public async Task Inactive_or_unknown_products_are_rejected()
    {
        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(10, 1m), new SaleLine(12, 1m)]));
        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(99, 1m)]));
        AssertNothingRecorded(100m);
    }

    [Theory]
    [InlineData(10, "0")]
    [InlineData(10, "-2")]
    [InlineData(10, "1.0001")]
    [InlineData(11, "1.5")]
    [InlineData(13, "0.004")] // 0.004 kg at 1.00 = 0.004, rounds to a 0.00 line total
    public async Task Invalid_quantities_are_rejected(int productId, string quantity)
    {
        decimal q = decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture);

        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(productId, q)]));
        AssertNothingRecorded(100m);
    }

    [Fact]
    public async Task Empty_duplicate_or_oversized_line_lists_are_rejected()
    {
        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, []));
        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, [new SaleLine(10, 1m), new SaleLine(10, 2m)]));
        List<SaleLine> tooMany = Enumerable.Range(1000, SaleLineRules.MaxLinesPerSale + 1).Select(id => new SaleLine(id, 1m)).ToList();
        await Assert.ThrowsAsync<BusinessException>(() => RecordSaleAsync(1, tooMany));
    }

    [Fact]
    public async Task Unknown_customer_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => RecordSaleAsync(404, [new SaleLine(10, 1m)]));
    }

    [Fact]
    public async Task Customer_cannot_read_another_customers_sale()
    {
        CreditSale sale = new(2, TestClock.StartDate, 1, DateTime.UtcNow) { TotalAmount = 10m };
        _sales.Setup(r => r.GetWithDetailsAsync(77, It.IsAny<CancellationToken>())).ReturnsAsync(sale);
        _customers.Setup(r => r.GetByUserIdAsync(500, It.IsAny<CancellationToken>())).ReturnsAsync(_customer); // customer 1

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(77, new Caller(500, UserRoles.Customer), CancellationToken.None));
        Assert.Same(sale, await _service.GetAsync(77, Staff, CancellationToken.None));
    }

    /// <summary>Every sale needs a unique Idempotency-Key.</summary>
    private async Task<CreditSale> RecordSaleAsync(int customerId, IReadOnlyList<SaleLine> lines)
    {
        return (await _service.RecordAsync(customerId, lines, Staff, Guid.NewGuid().ToString(), CancellationToken.None)).Sale;
    }

    private void Products(params Product[] products)
    {
        _products
            .Setup(r => r.GetByIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, CancellationToken _) => products.Where(p => ids.Contains(p.Id)).ToList());
    }

    private void AssertNothingRecorded(decimal expectedOutstanding)
    {
        Assert.Equal(expectedOutstanding, _customer.OutstandingBalance);
        Assert.Equal(0, _unitOfWork.SaveCount);
        _sales.Verify(r => r.Add(It.IsAny<CreditSale>()), Times.Never);
        _notifications.Verify(n => n.Add(It.IsAny<Notification>()), Times.Never);
    }
}
