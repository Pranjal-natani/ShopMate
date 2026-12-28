using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Time;

namespace ShopMate.Business.Shops;

/// <summary>The initialized shop together with its calendar settings.</summary>
/// <param name="InitializedOn">Initialization date in the shop's time zone.</param>
public sealed record ShopInfo(Shop Shop, string TimeZoneId, DateOnly InitializedOn);

/// <summary>
/// Remembers (per application instance) that the shop has been initialized. The shop row is never deleted, so once
/// true it stays true and later checks need no database query.
/// </summary>
public sealed class ShopInitializationState
{
    private volatile bool _initialized;

    public bool IsKnownInitialized => _initialized;

    public void MarkInitialized()
    {
        _initialized = true;
    }
}

/// <summary>
/// Setup by the Admin, in this order: initialize the single shop, then create the
/// initial Shopkeeper. Normal shop operations are only available after initialization.
/// </summary>
public sealed class ShopService(
    IShopRepository shops,
    IUserAccountService userAccounts,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock,
    ShopInitializationState state)
{
    public const string NotInitializedMessage =
        "The shop has not been initialized yet. The Admin must initialize the shop first.";

    private const string AlreadyInitializedMessage = "The shop has already been initialized.";
    private const string ShopkeeperExistsMessage = "The initial Shopkeeper account has already been created.";

    /// <summary>Throws <see cref="ConflictException"/> until the Admin has initialized the shop.</summary>
    public async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (state.IsKnownInitialized)
        {
            return;
        }

        if (!await shops.ExistsAsync(cancellationToken))
        {
            throw new ConflictException(NotInitializedMessage);
        }

        state.MarkInitialized();
    }

    /// <summary>
    /// Creates the initial Shopkeeper account, once, after the shop has been initialized. The account, the link on
    /// the shop record and the audit entry are saved in one transaction. A repeated request is a conflict; for two
    /// simultaneous requests the shop record's concurrency check lets only one commit, and the other one's account
    /// is rolled back.
    /// </summary>
    public async Task<UserAccount> CreateInitialShopkeeperAsync(
        string fullName, string email, string password, Caller caller, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Shop shop = await shops.GetForUpdateAsync(ct)
                ?? throw new ConflictException("Initialize the shop before creating the Shopkeeper account.");
            if (shop.ShopkeeperUserId is not null)
            {
                throw new ConflictException(ShopkeeperExistsMessage);
            }

            UserAccount account = await userAccounts.CreateAsync(
                fullName, email, password, UserRoles.Shopkeeper, caller.UserId, mustChangePassword: false, ct);
            shop.ShopkeeperUserId = account.Id;
            auditTrail.Record(caller.UserId, "Shop.InitialShopkeeperCreated", nameof(Shop),
                shop.Id.ToString(CultureInfo.InvariantCulture), new { ShopkeeperUserId = account.Id, account.Email });
            try
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (ConflictException exception)
            {
                // Another request linked its Shopkeeper first; this transaction (with its account) is rolled back.
                throw new ConflictException(ShopkeeperExistsMessage, exception);
            }

            return account;
        }, cancellationToken);
    }

    /// <summary>
    /// Creates the one and only shop record. A second initialization is refused as a conflict; the database enforces the
    /// same rule, so even simultaneous requests create only one shop.
    /// </summary>
    public async Task<ShopInfo> InitializeAsync(
        string name, string? address, string? phone, Caller caller, CancellationToken cancellationToken)
    {
        string validName = Required(name, "Shop name", 100);
        string? validAddress = Optional(address, "Shop address", 250);
        string? validPhone = string.IsNullOrWhiteSpace(phone) ? null : PhoneRules.Normalize(phone);

        if (await shops.GetAsync(cancellationToken) is not null)
        {
            throw new ConflictException(AlreadyInitializedMessage);
        }

        Shop shop = new()
        {
            Name = validName,
            Address = validAddress,
            Phone = validPhone,
            CreatedAt = clock.UtcNow,
            CreatedByUserId = caller.UserId
        };

        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                shops.Add(shop);
                await unitOfWork.SaveChangesAsync(ct);
                auditTrail.Record(caller.UserId, "Shop.Initialized", nameof(Shop),
                    shop.Id.ToString(CultureInfo.InvariantCulture),
                    new { shop.Name, shop.Address, shop.Phone, TimeZone = clock.TimeZone.Id });
                await unitOfWork.SaveChangesAsync(ct);
                return shop;
            }, cancellationToken);
        }
        catch (DuplicateValueException exception)
        {
            // Another initialization committed first: only one shop record can ever exist.
            throw new ConflictException(AlreadyInitializedMessage, exception);
        }

        state.MarkInitialized();
        return ToInfo(shop);
    }

    /// <summary>
    /// Changes the shop's name, address and phone (same rules as at initialization). The time zone and the
    /// initialization date never change, so business dates already recorded keep their meaning.
    /// </summary>
    public async Task<ShopInfo> UpdateDetailsAsync(
        string name, string? address, string? phone, Caller caller, CancellationToken cancellationToken)
    {
        string validName = Required(name, "Shop name", 100);
        string? validAddress = Optional(address, "Shop address", 250);
        string? validPhone = string.IsNullOrWhiteSpace(phone) ? null : PhoneRules.Normalize(phone);

        Shop shop = await shops.GetForUpdateAsync(cancellationToken)
            ?? throw new NotFoundException("The shop has not been initialized yet.");
        var before = new { shop.Name, shop.Address, shop.Phone };
        shop.Name = validName;
        shop.Address = validAddress;
        shop.Phone = validPhone;

        auditTrail.Record(caller.UserId, "Shop.Updated", nameof(Shop), shop.Id.ToString(CultureInfo.InvariantCulture),
            new { Before = before, After = new { shop.Name, shop.Address, shop.Phone } });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToInfo(shop);
    }

    /// <summary>The user id of the initial Shopkeeper; not found before it has been created.</summary>
    public async Task<int> GetInitialShopkeeperIdAsync(CancellationToken cancellationToken)
    {
        Shop? shop = await shops.GetAsync(cancellationToken);
        return shop?.ShopkeeperUserId
            ?? throw new NotFoundException("The initial Shopkeeper account has not been created yet.");
    }

    public async Task<ShopInfo> GetAsync(CancellationToken cancellationToken)
    {
        Shop shop = await shops.GetAsync(cancellationToken)
            ?? throw new NotFoundException("The shop has not been initialized yet.");
        return ToInfo(shop);
    }

    private ShopInfo ToInfo(Shop shop)
    {
        return new ShopInfo(shop, clock.TimeZone.Id, clock.DateOf(shop.CreatedAt));
    }

    private static string Required(string value, string field, int maxLength)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            throw new BusinessException($"{field} is required and must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    private static string? Optional(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessException($"{field} must be at most {maxLength} characters.");
        }

        return trimmed;
    }
}
