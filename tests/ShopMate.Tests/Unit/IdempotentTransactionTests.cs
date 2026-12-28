using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Payments;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Sales;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

/// <summary>Idempotency behaviour of CreditSaleService and PaymentService, including the simultaneous-duplicate path.</summary>
public class IdempotentTransactionTests
{
    private static readonly Caller Staff = new(20, UserRoles.Staff);
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);
    private static readonly SaleLine[] Lines = [new SaleLine(10, 2m)];

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IProductRepository> _products = new();
    private readonly Mock<ICreditSaleRepository> _sales = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly ShopClock _clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
    private readonly Customer _customer = new() { Id = 1, CreditLimit = 1000m, Status = CustomerStatus.Active };
    private readonly CreditSaleService _saleService;
    private readonly PaymentService _paymentService;

    public IdempotentTransactionTests()
    {
        _customers.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_customer);
        _products.Setup(r => r.GetByIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Product { Id = 10, Name = "Soap", Unit = MeasurementUnit.Piece, SellingPrice = 30m, IsActive = true }]);
        _saleService = new CreditSaleService(_customers.Object, _products.Object, _sales.Object, _notifications.Object, _audit.Object, _unitOfWork, _clock);
        _paymentService = new PaymentService(_customers.Object, _sales.Object, _payments.Object, _notifications.Object, _audit.Object, _unitOfWork, _clock);
    }

    [Fact]
    public async Task New_sale_stores_the_key_and_request_fingerprint()
    {
        SaleRecordingResult result = await _saleService.RecordAsync(1, Lines, Staff, "key-1", CancellationToken.None);

        Assert.False(result.Replayed);
        Assert.Equal("key-1", result.Sale.IdempotencyKey);
        Assert.Equal(IdempotencyRules.ForSale(Staff.UserId, 1, Lines), result.Sale.IdempotencyRequestHash);
    }

    [Fact]
    public async Task Repeated_sale_key_returns_the_original_without_recording_anything()
    {
        CreditSale original = ExistingSale("key-1", IdempotencyRules.ForSale(Staff.UserId, 1, Lines));

        SaleRecordingResult result = await _saleService.RecordAsync(1, Lines, Staff, "key-1", CancellationToken.None);

        Assert.True(result.Replayed);
        Assert.Same(original, result.Sale);
        _sales.Verify(r => r.Add(It.IsAny<CreditSale>()), Times.Never);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(0m, _customer.OutstandingBalance);
    }

    [Fact]
    public async Task Sale_key_reused_with_a_different_request_is_a_conflict()
    {
        ExistingSale("key-1", IdempotencyRules.ForSale(Staff.UserId, 1, [new SaleLine(10, 5m)]));

        ConflictException error = await Assert.ThrowsAsync<ConflictException>(() =>
            _saleService.RecordAsync(1, Lines, Staff, "key-1", CancellationToken.None));

        Assert.Equal(IdempotencyRules.KeyReusedMessage, error.Message);
        _sales.Verify(r => r.Add(It.IsAny<CreditSale>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]   // the unique index on IdempotencyKey rejected our insert
    [InlineData(false)]  // the customer row version changed (the other request committed first)
    public async Task Simultaneous_duplicate_sale_returns_the_committed_original(bool uniqueViolation)
    {
        CreditSale original = new(1, TestClock.StartDate, Staff.UserId, DateTime.UtcNow) { TotalAmount = 60m };
        original.SetIdempotency("key-1", IdempotencyRules.ForSale(Staff.UserId, 1, Lines));
        _sales.SetupSequence(r => r.GetByIdempotencyKeyAsync("key-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreditSale?)null)   // pre-check: not there yet
            .ReturnsAsync(original);           // after our rollback: committed by the other request
        _unitOfWork.FailNextSaveWith = uniqueViolation
            ? new DuplicateValueException("UX_CreditSales_IdempotencyKey")
            : new ConflictException("row version");

        SaleRecordingResult result = await _saleService.RecordAsync(1, Lines, Staff, "key-1", CancellationToken.None);

        Assert.True(result.Replayed);
        Assert.Same(original, result.Sale);
        Assert.Equal(1, _unitOfWork.DiscardCount);
    }

    [Fact]
    public async Task Conflict_without_a_committed_original_is_reported()
    {
        _unitOfWork.FailNextSaveWith = new ConflictException("row version");

        await Assert.ThrowsAsync<ConflictException>(() => _saleService.RecordAsync(1, Lines, Staff, "key-1", CancellationToken.None));
    }

    [Theory]
    [InlineData("bad key!")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Missing_or_invalid_key_is_rejected_before_anything_happens(string? key)
    {
        await Assert.ThrowsAsync<BusinessException>(() => _saleService.RecordAsync(1, Lines, Staff, key, CancellationToken.None));
        await Assert.ThrowsAsync<BusinessException>(() => _paymentService.RecordAsync(1, 10m, PaymentMethod.Cash, null, Shopkeeper, key, CancellationToken.None));
        _sales.Verify(r => r.Add(It.IsAny<CreditSale>()), Times.Never);
        _payments.Verify(r => r.Add(It.IsAny<Payment>()), Times.Never);
        _customers.Verify(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Repeated_payment_key_returns_the_original_without_a_second_allocation()
    {
        Payment original = new()
        {
            Id = 9, CustomerId = 1, Amount = 40m, Method = PaymentMethod.Upi, PaymentDate = TestClock.StartDate,
            IdempotencyKey = "pay-1",
            IdempotencyRequestHash = IdempotencyRules.ForPayment(Shopkeeper.UserId, 1, 40m, PaymentMethod.Upi, null)
        };
        _payments.Setup(r => r.GetByIdempotencyKeyAsync("pay-1", It.IsAny<CancellationToken>())).ReturnsAsync(original);
        _customer.Charge(60m, DateTime.UtcNow);

        PaymentResult result = await _paymentService.RecordAsync(1, 40m, PaymentMethod.Upi, null, Shopkeeper, "pay-1", CancellationToken.None);

        Assert.True(result.Replayed);
        Assert.Same(original, result.Payment);
        Assert.Equal(60m, result.OutstandingAfterPayment);
        _payments.Verify(r => r.Add(It.IsAny<Payment>()), Times.Never);
        _sales.Verify(r => r.GetOpenSalesInFifoOrderAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Payment_key_reused_with_a_different_amount_is_a_conflict()
    {
        _payments.Setup(r => r.GetByIdempotencyKeyAsync("pay-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Payment
        {
            CustomerId = 1, Amount = 40m, IdempotencyKey = "pay-1",
            IdempotencyRequestHash = IdempotencyRules.ForPayment(Shopkeeper.UserId, 1, 40m, PaymentMethod.Upi, null)
        });

        await Assert.ThrowsAsync<ConflictException>(() =>
            _paymentService.RecordAsync(1, 50m, PaymentMethod.Upi, null, Shopkeeper, "pay-1", CancellationToken.None));
    }

    [Fact]
    public async Task New_payment_stores_the_key_and_fingerprint()
    {
        CreditSale sale = new(1, TestClock.StartDate, 1, DateTime.UtcNow) { TotalAmount = 100m };
        _customer.Charge(100m, DateTime.UtcNow);
        _sales.Setup(r => r.GetOpenSalesInFifoOrderAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync([sale]);

        PaymentResult result = await _paymentService.RecordAsync(1, 40m, PaymentMethod.Cash, null, Shopkeeper, "pay-2", CancellationToken.None);

        Assert.False(result.Replayed);
        Assert.Equal("pay-2", result.Payment.IdempotencyKey);
        Assert.Equal(IdempotencyRules.ForPayment(Shopkeeper.UserId, 1, 40m, PaymentMethod.Cash, null), result.Payment.IdempotencyRequestHash);
        Assert.Equal(60m, result.OutstandingAfterPayment);
    }

    private CreditSale ExistingSale(string key, string hash)
    {
        CreditSale sale = new(1, TestClock.StartDate, Staff.UserId, DateTime.UtcNow) { TotalAmount = 60m };
        sale.SetIdempotency(key, hash);
        _sales.Setup(r => r.GetByIdempotencyKeyAsync(key, It.IsAny<CancellationToken>())).ReturnsAsync(sale);
        return sale;
    }
}
