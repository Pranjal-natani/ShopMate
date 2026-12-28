using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Payments;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class PaymentServiceTests
{
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<ICreditSaleRepository> _sales = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly PaymentService _service;
    private readonly Customer _customer = new() { Id = 1, CreditLimit = 1000m, Status = CustomerStatus.Active };
    private readonly List<CreditSale> _openSales = [];

    public PaymentServiceTests()
    {
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        _service = new PaymentService(
            _customers.Object, _sales.Object, _payments.Object, _notifications.Object, _audit.Object, _unitOfWork, clock);
        _customers.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_customer);
        _sales.Setup(r => r.GetOpenSalesInFifoOrderAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(() => _openSales);
    }

    [Fact]
    public async Task Allocates_fifo_with_partial_and_full_payments()
    {
        CreditSale oldest = Sale(100m), middle = Sale(50m), newest = Sale(30m);

        PaymentResult result = await _service.RecordAsync(1, 120m, PaymentMethod.Upi, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.Equal(60m, result.OutstandingAfterPayment);
        Assert.Equal(60m, _customer.OutstandingBalance);
        Assert.Equal([(oldest, 100m), (middle, 20m)], result.Payment.Allocations.Select(a => (a.CreditSale, a.Amount)));
        Assert.All(result.Payment.Allocations, a => Assert.Equal(1, a.CustomerId));
        Assert.Equal((SaleStatus.Paid, SaleStatus.PartiallyPaid, SaleStatus.Unpaid), (oldest.Status, middle.Status, newest.Status));
        Assert.Equal(TestClock.StartDate, result.Payment.PaymentDate);
        _payments.Verify(r => r.Add(result.Payment), Times.Once);
        _notifications.Verify(n => n.Add(It.Is<Notification>(x => x.Type == NotificationType.PaymentRecorded)), Times.Once);
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Payment.Recorded", "Payment", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
    }

    [Fact]
    public async Task Paying_the_full_outstanding_settles_every_sale()
    {
        CreditSale a = Sale(10.10m), b = Sale(20.20m);

        PaymentResult result = await _service.RecordAsync(1, 30.30m, PaymentMethod.Cash, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.Equal(0m, result.OutstandingAfterPayment);
        Assert.Equal((SaleStatus.Paid, SaleStatus.Paid), (a.Status, b.Status));
        Assert.Equal(30.30m, result.Payment.Allocations.Sum(x => x.Amount));
    }

    [Fact]
    public async Task Payment_above_outstanding_or_without_outstanding_is_rejected()
    {
        Sale(50m);
        await Assert.ThrowsAsync<BusinessException>(() => _service.RecordAsync(1, 50.01m, PaymentMethod.Cash, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));

        _openSales.Clear();
        _customer.ApplyPayment(_customer.OutstandingBalance, DateTime.UtcNow);
        await Assert.ThrowsAsync<BusinessException>(() => _service.RecordAsync(1, 1m, PaymentMethod.Cash, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.005")]
    public async Task Invalid_amounts_are_rejected(string amount)
    {
        Sale(100m);

        await Assert.ThrowsAsync<BusinessException>(() => _service.RecordAsync(
            1, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), PaymentMethod.Cash, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));
        Assert.Equal(100m, _customer.OutstandingBalance);
    }

    [Fact]
    public async Task Future_payment_dates_and_unknown_methods_are_rejected()
    {
        Sale(100m, daysAgo: 6);

        await Assert.ThrowsAsync<BusinessException>(() => _service.RecordAsync(1, 10m, PaymentMethod.Cash, TestClock.StartDate.AddDays(1), Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));
        await Assert.ThrowsAsync<BusinessException>(() => _service.RecordAsync(1, 10m, (PaymentMethod)42, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));
        PaymentResult backdated = await _service.RecordAsync(1, 10m, PaymentMethod.Cash, TestClock.StartDate.AddDays(-5), Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None);
        Assert.Equal(TestClock.StartDate.AddDays(-5), backdated.Payment.PaymentDate);
    }

    [Fact]
    public async Task Payment_date_does_not_affect_fifo_and_may_precede_the_sales_it_settles()
    {
        // BRD 5.2 example: a payment dated 2026-12-10 settles a sale due 2026-12-20 (made 2026-12-13).
        CreditSale older = Sale(50m, daysAgo: 4);
        CreditSale newer = Sale(50m, daysAgo: 1);

        PaymentResult result = await _service.RecordAsync(
            1, 70m, PaymentMethod.Upi, TestClock.StartDate.AddDays(-10), Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None);

        // FIFO still goes by sale date (then sale id): the older sale is paid first, whatever the payment date.
        Assert.Equal([(older, 50m), (newer, 20m)], result.Payment.Allocations.Select(a => (a.CreditSale, a.Amount)));
        Assert.Equal((0m, 30m), (older.BalanceDue, newer.BalanceDue));
        Assert.Equal(TestClock.StartDate.AddDays(-10), result.Payment.PaymentDate);
        Assert.Equal(30m, _customer.OutstandingBalance);
    }

    [Fact]
    public async Task Inconsistent_balance_is_refused_instead_of_recording_an_unallocated_payment()
    {
        Sale(50m);
        _customer.Charge(30m, DateTime.UtcNow); // 80.00 outstanding, 30 more than the open sales: corrupt state

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RecordAsync(1, 80m, PaymentMethod.Cash, null, Shopkeeper, Guid.NewGuid().ToString(), CancellationToken.None));
        Assert.Equal(0, _unitOfWork.SaveCount);
        _payments.Verify(r => r.Add(It.IsAny<Payment>()), Times.Never);
    }

    private CreditSale Sale(decimal total, int? daysAgo = null)
    {
        CreditSale sale = new(1, TestClock.StartDate.AddDays(-(daysAgo ?? _openSales.Count)), 1, DateTime.UtcNow) { TotalAmount = total };
        _openSales.Add(sale);
        _customer.Charge(total, DateTime.UtcNow);
        return sale;
    }
}
