using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Shops;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class ShopServiceTests
{
    private static readonly Caller Admin = new(1, UserRoles.Admin);

    private readonly Mock<IShopRepository> _shops = new();
    private readonly Mock<IUserAccountService> _accounts = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly ShopInitializationState _state = new();
    private readonly ShopService _service;

    public ShopServiceTests()
    {
        // 20:00 UTC on 20 Dec is already 21 Dec in the shop's time zone.
        TestClock time = new() { Now = new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero) };
        _service = new ShopService(_shops.Object, _accounts.Object, _audit.Object, _unitOfWork,
            new ShopClock(time, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")), _state);
    }

    [Fact]
    public async Task Operations_are_refused_until_the_shop_is_initialized_and_the_answer_is_then_cached()
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.EnsureInitializedAsync(CancellationToken.None));

        _shops.Setup(r => r.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await _service.EnsureInitializedAsync(CancellationToken.None);
        await _service.EnsureInitializedAsync(CancellationToken.None);

        Assert.True(_state.IsKnownInitialized);
        _shops.Verify(r => r.ExistsAsync(It.IsAny<CancellationToken>()), Times.Exactly(2)); // the third call used the cache
    }

    [Fact]
    public async Task Each_application_instance_checks_the_database_until_it_sees_the_shop_initialized()
    {
        // Two application instances (each has its own ShopInitializationState) share one database.
        bool initialized = false;
        _shops.Setup(r => r.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => initialized);
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        ShopInitializationState stateA = new();
        ShopInitializationState stateB = new();
        ShopService instanceA = new(_shops.Object, _accounts.Object, _audit.Object, _unitOfWork, clock, stateA);
        ShopService instanceB = new(_shops.Object, _accounts.Object, _audit.Object, _unitOfWork, clock, stateB);

        // Before initialization both refuse, every time; a refusal is never cached.
        await Assert.ThrowsAsync<ConflictException>(() => instanceA.EnsureInitializedAsync(CancellationToken.None));
        await Assert.ThrowsAsync<ConflictException>(() => instanceB.EnsureInitializedAsync(CancellationToken.None));
        await Assert.ThrowsAsync<ConflictException>(() => instanceA.EnsureInitializedAsync(CancellationToken.None));
        Assert.False(stateA.IsKnownInitialized || stateB.IsKnownInitialized);

        // The shop is initialized (through either instance): both allow the next request without a restart.
        initialized = true;
        await instanceA.EnsureInitializedAsync(CancellationToken.None);
        await instanceB.EnsureInitializedAsync(CancellationToken.None);
        Assert.True(stateA.IsKnownInitialized && stateB.IsKnownInitialized);

        // A restarted instance (new state) starts unknown and reads the database again.
        ShopInitializationState restarted = new();
        await new ShopService(_shops.Object, _accounts.Object, _audit.Object, _unitOfWork, clock, restarted).EnsureInitializedAsync(CancellationToken.None);
        Assert.True(restarted.IsKnownInitialized);
    }

    [Fact]
    public async Task Initializing_through_this_instance_marks_it_initialized_at_once()
    {
        await _service.InitializeAsync("Shop", null, null, Admin, CancellationToken.None);

        Assert.True(_state.IsKnownInitialized);
        await _service.EnsureInitializedAsync(CancellationToken.None); // no database check needed
        _shops.Verify(r => r.ExistsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Initial_shopkeeper_requires_an_initialized_shop()
    {
        ConflictException error = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CreateInitialShopkeeperAsync("Owner", "owner@example.com", "Password123", Admin, CancellationToken.None));

        Assert.Contains("Initialize the shop", error.Message, StringComparison.Ordinal);
        _accounts.Verify(a => a.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Initial_shopkeeper_is_created_once_and_linked_to_the_shop()
    {
        Shop shop = new() { Id = 1, Name = "Shop" };
        _shops.Setup(r => r.GetForUpdateAsync(It.IsAny<CancellationToken>())).ReturnsAsync(shop);
        _accounts.Setup(a => a.CreateAsync("Owner", "owner@example.com", "Password123", UserRoles.Shopkeeper, Admin.UserId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserAccount(42, "Owner", "owner@example.com", UserRoles.Shopkeeper, true, DateTime.UtcNow));

        UserAccount account = await _service.CreateInitialShopkeeperAsync("Owner", "owner@example.com", "Password123", Admin, CancellationToken.None);

        Assert.Equal((42, 42), (account.Id, shop.ShopkeeperUserId));
        _audit.Verify(a => a.Record(Admin.UserId, "Shop.InitialShopkeeperCreated", "Shop", "1", It.IsAny<object>()), Times.Once);
        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CreateInitialShopkeeperAsync("Second", "second@example.com", "Password123", Admin, CancellationToken.None));
        _accounts.Verify(a => a.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Simultaneous_initial_shopkeeper_creation_rejected_by_the_concurrency_check_is_a_conflict()
    {
        _shops.Setup(r => r.GetForUpdateAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Shop { Id = 1, Name = "Shop" });
        _accounts.Setup(a => a.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserAccount(43, "Owner", "owner@example.com", UserRoles.Shopkeeper, true, DateTime.UtcNow));
        _unitOfWork.FailNextSaveWith = new ConflictException("row changed");

        ConflictException error = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CreateInitialShopkeeperAsync("Owner", "owner@example.com", "Password123", Admin, CancellationToken.None));
        Assert.Contains("already been created", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Initializes_the_shop_once_with_audit_and_the_shop_time_zone()
    {
        ShopInfo info = await _service.InitializeAsync("  Sharma Store ", " Market Road ", "98765 43210", Admin, CancellationToken.None);

        Assert.Equal(("Sharma Store", "Market Road", "9876543210"), (info.Shop.Name, info.Shop.Address, info.Shop.Phone));
        Assert.Equal(Admin.UserId, info.Shop.CreatedByUserId);
        Assert.Equal(1, info.Shop.SingletonKey);
        Assert.Equal(new DateOnly(2026, 12, 21), info.InitializedOn);
        Assert.Contains("Kolkata", info.TimeZoneId, StringComparison.OrdinalIgnoreCase);
        _shops.Verify(r => r.Add(info.Shop), Times.Once);
        _audit.Verify(a => a.Record(Admin.UserId, "Shop.Initialized", "Shop", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
    }

    [Fact]
    public async Task Repeated_initialization_is_a_conflict()
    {
        _shops.Setup(r => r.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Shop { Id = 1, Name = "Existing" });

        await Assert.ThrowsAsync<ConflictException>(() => _service.InitializeAsync("Another", null, null, Admin, CancellationToken.None));
        _shops.Verify(r => r.Add(It.IsAny<Shop>()), Times.Never);
    }

    [Fact]
    public async Task Simultaneous_initialization_rejected_by_the_database_is_a_conflict()
    {
        _unitOfWork.FailNextSaveWith = new DuplicateValueException("UX_Shops_SingletonKey");

        await Assert.ThrowsAsync<ConflictException>(() => _service.InitializeAsync("Shop", null, null, Admin, CancellationToken.None));
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData("Shop", null, "12345")]
    [InlineData("Shop", null, "phone-number")]
    public async Task Invalid_details_are_rejected(string name, string? address, string? phone)
    {
        await Assert.ThrowsAsync<BusinessException>(() => _service.InitializeAsync(name, address, phone, Admin, CancellationToken.None));
        _shops.Verify(r => r.Add(It.IsAny<Shop>()), Times.Never);
    }

    [Fact]
    public async Task Reading_an_uninitialized_shop_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(CancellationToken.None));
    }
}
