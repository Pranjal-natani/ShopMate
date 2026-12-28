using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Payments;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class PaymentReversalServiceTests
{
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly PaymentReversalService _service;
    private readonly Customer _customer = new() { Id = 1, CreditLimit = 1000m, Status = CustomerStatus.Active };
    private readonly CreditSale _older;
    private readonly CreditSale _newer;
    private readonly Payment _payment;

    public PaymentReversalServiceTests()
    {
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        _service = new PaymentReversalService(_customers.Object, _payments.Object, _notifications.Object, _audit.Object, _unitOfWork, clock);

        // Sales of 100.00 and 50.00; a payment of 120.00 was allocated FIFO: 100.00 + 20.00.
        _older = new CreditSale(1, TestClock.StartDate.AddDays(-3), 1, DateTime.UtcNow) { TotalAmount = 100m };
        _newer = new CreditSale(1, TestClock.StartDate.AddDays(-1), 1, DateTime.UtcNow) { TotalAmount = 50m };
        _older.ApplyPayment(100m);
        _newer.ApplyPayment(20m);
        _customer.Charge(150m, DateTime.UtcNow);
        _customer.ApplyPayment(120m, DateTime.UtcNow);
        _payment = new Payment { Id = 9, CustomerId = 1, Amount = 120m, Method = PaymentMethod.Upi, PaymentDate = TestClock.StartDate };
        _payment.Allocations.Add(new PaymentAllocation { Id = 1, CreditSale = _older, CustomerId = 1, Amount = 100m });
        _payment.Allocations.Add(new PaymentAllocation { Id = 2, CreditSale = _newer, CustomerId = 1, Amount = 20m });

        _payments.Setup(r => r.GetForReversalAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(_payment);
        _customers.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_customer);
    }

    [Fact]
    public async Task Reversal_restores_every_allocated_sale_and_the_customer_balance()
    {
        PaymentReversalResult result = await _service.ReverseAsync(9, "Entered 120 instead of 12", Shopkeeper, CancellationToken.None);

        Assert.True(_payment.IsReversed);
        Assert.Equal((10, "Entered 120 instead of 12"), (_payment.ReversedByUserId!.Value, _payment.ReversalReason!));
        Assert.Equal(120m, _payment.Amount); // the original amount is never overwritten
        Assert.Equal(2, _payment.Allocations.Count); // allocations stay as history
        Assert.Equal((0m, SaleStatus.Unpaid), (_older.PaidAmount, _older.Status));
        Assert.Equal((0m, SaleStatus.Unpaid), (_newer.PaidAmount, _newer.Status));
        Assert.Equal(150m, _customer.OutstandingBalance);
        Assert.Equal(150m, result.OutstandingAfterReversal);
        Assert.Equal([(_older, 100m), (_newer, 20m)], result.Restored.Select(r => (r.Sale, r.Amount)));
        _notifications.Verify(n => n.Add(It.Is<Notification>(x =>
            x.Type == NotificationType.PaymentReversed && x.PaymentId == 9 && x.CreditSaleId == null && x.Message.Contains("was reversed"))), Times.Once);
        _audit.Verify(a => a.Record(10, "Payment.Reversed", "Payment", "9", It.IsAny<object>()), Times.Once);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_payment_reverses_only_once()
    {
        await _service.ReverseAsync(9, "Wrong customer", Shopkeeper, CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(() => _service.ReverseAsync(9, "Again", Shopkeeper, CancellationToken.None));
        Assert.Equal(150m, _customer.OutstandingBalance);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_reason_is_required(string? reason)
    {
        await Assert.ThrowsAsync<BusinessException>(() => _service.ReverseAsync(9, reason, Shopkeeper, CancellationToken.None));
        Assert.False(_payment.IsReversed);
        Assert.Equal((100m, 20m, 30m), (_older.PaidAmount, _newer.PaidAmount, _customer.OutstandingBalance));
    }

    [Fact]
    public async Task An_unknown_payment_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ReverseAsync(99, "Mistake", Shopkeeper, CancellationToken.None));
    }

    [Fact]
    public async Task An_inconsistent_allocation_aborts_the_reversal()
    {
        _newer.RevertPayment(20m); // the sale no longer contains the allocated 20.00

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReverseAsync(9, "Mistake", Shopkeeper, CancellationToken.None));
        Assert.False(_payment.IsReversed);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }
}
