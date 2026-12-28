using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Exceptions;

namespace ShopMate.Tests.Unit;

public class AccountManagementServiceTests
{
    private static readonly Caller Admin = new(1, UserRoles.Admin);
    private static readonly Caller Shopkeeper = new(2, UserRoles.Shopkeeper);

    private readonly Mock<IUserAccountService> _accounts = new();
    private readonly AccountManagementService _service;

    public AccountManagementServiceTests()
    {
        _service = new AccountManagementService(_accounts.Object);
        Account(1, UserRoles.Admin);
        Account(2, UserRoles.Shopkeeper);
        Account(3, UserRoles.Staff);
        Account(4, UserRoles.Customer);
        Account(5, UserRoles.Shopkeeper);
    }

    [Fact]
    public void Admin_manages_only_the_shopkeeper_and_shopkeeper_only_staff()
    {
        Assert.Equal([UserRoles.Shopkeeper], AccountManagementService.ManageableRoles(Admin));
        Assert.Equal([UserRoles.Staff], AccountManagementService.ManageableRoles(Shopkeeper));
        Assert.Empty(AccountManagementService.ManageableRoles(new Caller(3, UserRoles.Staff)));
        Assert.Empty(AccountManagementService.ManageableRoles(new Caller(4, UserRoles.Customer)));
    }

    [Fact]
    public async Task Admin_can_deactivate_the_shopkeeper_but_not_staff_or_customer_accounts()
    {
        await _service.SetActiveAsync(Admin, 2, false, CancellationToken.None);
        await Assert.ThrowsAsync<NotFoundException>(() => _service.SetActiveAsync(Admin, 3, false, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ResetPasswordAsync(Admin, 4, "NewPassword123", CancellationToken.None));

        _accounts.Verify(a => a.SetActiveAsync(2, false, Admin.UserId, It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(a => a.SetActiveAsync(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(a => a.ResetPasswordAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Nobody_can_manage_admin_accounts_or_themselves()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(Admin, 1, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.SetActiveAsync(Admin, 1, false, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ResetPasswordAsync(Admin, 1, "NewPassword123", CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.SetActiveAsync(Shopkeeper, 2, false, CancellationToken.None));
        _accounts.Verify(a => a.SetActiveAsync(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _accounts.Verify(a => a.ResetPasswordAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(1)] // admin
    [InlineData(4)] // customer
    [InlineData(5)] // another shopkeeper
    [InlineData(99)] // unknown
    public async Task Shopkeeper_cannot_see_or_manage_accounts_other_than_staff(int userId)
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(Shopkeeper, userId, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ResetPasswordAsync(Shopkeeper, userId, "NewPassword123", CancellationToken.None));
    }

    [Fact]
    public async Task Shopkeeper_resets_a_staff_password_as_the_actor()
    {
        await _service.ResetPasswordAsync(Shopkeeper, 3, "NewPassword123", CancellationToken.None);

        _accounts.Verify(a => a.ResetPasswordAsync(3, "NewPassword123", Shopkeeper.UserId, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task List_is_limited_to_manageable_roles_and_rejects_other_role_filters()
    {
        await _service.ListAsync(Shopkeeper, null, true, " ravi ", CancellationToken.None);
        await _service.ListAsync(Shopkeeper, "staff", null, null, CancellationToken.None);

        _accounts.Verify(a => a.ListAsync(
            It.Is<IReadOnlyCollection<string>>(r => r.SequenceEqual(new[] { UserRoles.Staff })), true, "ravi",
            AccountManagementService.MaxListResults, It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(a => a.ListAsync(
            It.Is<IReadOnlyCollection<string>>(r => r.SequenceEqual(new[] { UserRoles.Staff })), null, null,
            AccountManagementService.MaxListResults, It.IsAny<CancellationToken>()), Times.Once);
        await Assert.ThrowsAsync<BusinessException>(() => _service.ListAsync(Shopkeeper, "CUSTOMER", null, null, CancellationToken.None));
        await Assert.ThrowsAsync<BusinessException>(() => _service.ListAsync(Admin, "STAFF", null, null, CancellationToken.None));
        await Assert.ThrowsAsync<BusinessException>(() => _service.ListAsync(Admin, "ADMIN", null, null, CancellationToken.None));
    }

    [Fact]
    public async Task Staff_and_customers_manage_nothing()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(new Caller(3, UserRoles.Staff), 3, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.SetActiveAsync(new Caller(4, UserRoles.Customer), 3, false, CancellationToken.None));
    }

    private void Account(int id, string role)
    {
        _accounts.Setup(a => a.GetByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserAccount(id, $"User {id}", $"u{id}@shopmate.test", role, true, DateTime.UtcNow));
    }
}
