using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class CustomerServiceTests
{
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);

    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IUserAccountService> _userAccounts = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly Mock<ICreditLimitHistoryRepository> _history = new();
    private readonly List<CreditLimitHistory> _historyEntries = [];
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly TestClock _clock = new();
    private readonly CustomerService _service;

    public CustomerServiceTests()
    {
        _history.Setup(h => h.Add(It.IsAny<CreditLimitHistory>())).Callback<CreditLimitHistory>(_historyEntries.Add);
        _userAccounts
            .Setup(u => u.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), UserRoles.Customer, It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, string email, string _, string role, int _, bool _, CancellationToken _) =>
                new UserAccount(55, name, email, role, true, DateTime.UtcNow));
        _service = new CustomerService(_customers.Object, _userAccounts.Object, _history.Object, _audit.Object, _unitOfWork,
            new ShopClock(_clock, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")));
    }

    private Task<Customer> RegisterAsync(string name = "Amit", string phone = "9876543210", decimal creditLimit = 5000m)
    {
        return _service.CreateAsync(name, phone, creditLimit, "amit@example.com", "Password123", Shopkeeper, CancellationToken.None);
    }

    [Fact]
    public async Task Registration_records_the_first_credit_limit_assignment()
    {
        Customer customer = await RegisterAsync();

        CreditLimitHistory entry = Assert.Single(_historyEntries);
        Assert.Equal((customer.Id, (decimal?)null, 5000m, Shopkeeper.UserId), (entry.CustomerId, entry.PreviousCreditLimit, entry.NewCreditLimit, entry.ChangedByUserId));
        Assert.Equal(_clock.Now.UtcDateTime, entry.ChangedAt);
    }

    [Fact]
    public async Task Each_change_records_previous_and_new_limit_actor_and_time_in_the_same_save()
    {
        Customer customer = ExistingCustomer(creditLimit: 1000m);

        await _service.UpdateCreditLimitAsync(customer.Id, 2500m, Shopkeeper, CancellationToken.None);
        _clock.AdvanceDays(1);
        await _service.UpdateCreditLimitAsync(customer.Id, 1800.50m, Shopkeeper, CancellationToken.None);

        Assert.Equal(2, _historyEntries.Count);
        Assert.Equal(((decimal?)1000m, 2500m), (_historyEntries[0].PreviousCreditLimit, _historyEntries[0].NewCreditLimit));
        Assert.Equal(((decimal?)2500m, 1800.50m), (_historyEntries[1].PreviousCreditLimit, _historyEntries[1].NewCreditLimit));
        Assert.All(_historyEntries, e => Assert.Equal((7, Shopkeeper.UserId), (e.CustomerId, e.ChangedByUserId)));
        Assert.Equal(_clock.Now.UtcDateTime, _historyEntries[1].ChangedAt);
        Assert.Equal(2, _unitOfWork.SaveCount); // limit, history and audit saved together: one save per change
    }

    [Fact]
    public async Task Unchanged_limit_records_nothing_and_saves_nothing()
    {
        Customer customer = ExistingCustomer(creditLimit: 1000m);

        await _service.UpdateCreditLimitAsync(customer.Id, 1000.00m, Shopkeeper, CancellationToken.None);

        Assert.Empty(_historyEntries);
        Assert.Equal(0, _unitOfWork.SaveCount);
        _audit.Verify(a => a.Record(It.IsAny<int?>(), "Customer.CreditLimitChanged", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public async Task Failed_save_propagates_so_the_limit_and_history_are_not_committed()
    {
        Customer customer = ExistingCustomer(creditLimit: 1000m);
        _unitOfWork.FailNextSaveWith = new ConflictException("row version");

        await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateCreditLimitAsync(customer.Id, 3000m, Shopkeeper, CancellationToken.None));
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task History_paging_is_validated(int page, int pageSize)
    {
        ExistingCustomer();

        await Assert.ThrowsAsync<BusinessException>(() => _service.GetCreditLimitHistoryAsync(7, page, pageSize, CancellationToken.None));
    }

    [Fact]
    public async Task History_of_an_unknown_customer_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetCreditLimitHistoryAsync(404, 1, 20, CancellationToken.None));
    }

    [Fact]
    public async Task Create_normalizes_phone_starts_active_with_zero_outstanding_and_audits()
    {
        Customer customer = await RegisterAsync("  Amit Sharma ", "98765 43210");

        Assert.Equal("Amit Sharma", customer.Name);
        Assert.Equal(55, customer.UserId); // the login account is linked at registration
        Assert.Equal("9876543210", customer.Phone);
        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.Equal(0m, customer.OutstandingBalance);
        Assert.Equal(5000m, customer.AvailableCredit);
        Assert.Equal(Shopkeeper.UserId, customer.CreatedByUserId);
        _customers.Verify(r => r.Add(customer), Times.Once);
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Customer.Created", "Customer", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData("Amit", "9876543210", "-1")]
    [InlineData("Amit", "9876543210", "100.555")]
    [InlineData("Amit", "12345", "100")]
    [InlineData("Amit", "98765abcde", "100")]
    [InlineData("Amit", "+123456789012345", "100")] // 16 characters: longer than a stored phone
    [InlineData("Amit", "9876543210", "10000000000")] // above the largest amount
    [InlineData("   ", "9876543210", "100")]
    public async Task Create_rejects_invalid_input_without_saving(string name, string phone, string creditLimit)
    {
        decimal limit = decimal.Parse(creditLimit, System.Globalization.CultureInfo.InvariantCulture);

        await Assert.ThrowsAsync<BusinessException>(() => RegisterAsync(name, phone, limit));

        _customers.Verify(r => r.Add(It.IsAny<Customer>()), Times.Never);
        // Customer details are validated before the login account is created.
        _userAccounts.Verify(u => u.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Registration_creates_a_customer_role_login_with_the_customer_name_and_given_credentials()
    {
        Customer customer = await RegisterAsync("Amit Sharma");

        // The Shopkeeper chose the password: the customer must change it at the first login.
        _userAccounts.Verify(u => u.CreateAsync("Amit Sharma", "amit@example.com", "Password123", UserRoles.Customer, Shopkeeper.UserId, true, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(55, customer.UserId);
    }

    [Fact]
    public async Task Rejected_login_details_create_no_customer()
    {
        _userAccounts
            .Setup(u => u.CreateAsync(It.IsAny<string>(), "taken@example.com", It.IsAny<string>(), UserRoles.Customer, It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessException("An account with this email already exists."));

        await Assert.ThrowsAsync<BusinessException>(() =>
            _service.CreateAsync("Amit", "9876543210", 100m, "taken@example.com", "Password123", Shopkeeper, CancellationToken.None));

        _customers.Verify(r => r.Add(It.IsAny<Customer>()), Times.Never);
        Assert.Empty(_historyEntries);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Credit_limit_can_be_lowered_below_outstanding_making_available_credit_negative()
    {
        Customer customer = ExistingCustomer(creditLimit: 2000m, outstanding: 1500m);

        await _service.UpdateCreditLimitAsync(customer.Id, 1000m, Shopkeeper, CancellationToken.None);

        Assert.Equal(1000m, customer.CreditLimit);
        Assert.Equal(-500m, customer.AvailableCredit);
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Customer.CreditLimitChanged", "Customer", "7", It.IsAny<object>()), Times.Once);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Customer_caller_cannot_read_another_customers_record()
    {
        Customer customer = ExistingCustomer();
        customer.UserId = 99;

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.GetAsync(customer.Id, new Caller(50, UserRoles.Customer), CancellationToken.None));
        Assert.Same(customer, await _service.GetAsync(customer.Id, new Caller(99, UserRoles.Customer), CancellationToken.None));
        Assert.Same(customer, await _service.GetAsync(customer.Id, new Caller(3, UserRoles.Staff), CancellationToken.None));
    }

    [Fact]
    public async Task Status_change_is_audited_and_setting_the_same_status_saves_nothing()
    {
        Customer customer = ExistingCustomer();

        await _service.ChangeStatusAsync(customer.Id, CustomerStatus.Active, Shopkeeper, CancellationToken.None);
        Assert.Equal(0, _unitOfWork.SaveCount);

        await _service.ChangeStatusAsync(customer.Id, CustomerStatus.Blocked, Shopkeeper, CancellationToken.None);
        Assert.Equal(CustomerStatus.Blocked, customer.Status);
        Assert.Equal(0, customer.UserId); // the login is not touched by a status change
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Customer.StatusChanged", "Customer", "7", It.IsAny<object>()), Times.Once);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Shopkeeper_resets_the_customer_login_password_as_the_actor()
    {
        Customer customer = ExistingCustomer();
        customer.UserId = 55;

        await _service.ResetLoginPasswordAsync(customer.Id, "NewPass123", Shopkeeper, CancellationToken.None);

        _userAccounts.Verify(u => u.ResetPasswordAsync(55, "NewPass123", Shopkeeper.UserId, true, It.IsAny<CancellationToken>()), Times.Once);
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ResetLoginPasswordAsync(404, "NewPass123", Shopkeeper, CancellationToken.None));
    }

    [Fact]
    public async Task Missing_customer_throws_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.UpdateCreditLimitAsync(404, 100m, Shopkeeper, CancellationToken.None));
    }

    private Customer ExistingCustomer(decimal creditLimit = 1000m, decimal outstanding = 0m)
    {
        Customer customer = new()
        {
            Id = 7,
            Name = "Amit",
            Phone = "9876543210",
            CreditLimit = creditLimit,
            OutstandingBalance = outstanding,
            Status = CustomerStatus.Active
        };
        _customers.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(customer);
        return customer;
    }
}
