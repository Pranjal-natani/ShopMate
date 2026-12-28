using System.ComponentModel.DataAnnotations;

using ShopMate.Business.Shops;

namespace ShopMate.Server.Contracts.Shops;

/// <summary>Shop details, used both to initialize the shop and to change its details later.</summary>
public sealed class ShopDetailsRequest
{
    /// <example>Sharma General Store</example>
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    /// <example>12 Market Road, Jaipur</example>
    [StringLength(250)]
    public string? Address { get; init; }

    /// <summary>Optional. 10 to 15 digits, optionally starting with '+'.</summary>
    /// <example>9876543210</example>
    [StringLength(15)]
    public string? Phone { get; init; }
}

/// <param name="ShopId">Shop id (there is only one shop).</param>
/// <param name="Name">Shop name.</param>
/// <param name="Address">Shop address, if given.</param>
/// <param name="Phone">Shop phone, if given.</param>
/// <param name="TimeZone">Configured shop time zone used for sale dates, due dates and overdue checks.</param>
/// <param name="InitializedAt">Initialization time (UTC).</param>
/// <param name="InitializedOn">Initialization date in the shop's time zone.</param>
public sealed record ShopResponse(
    int ShopId, string Name, string? Address, string? Phone, string TimeZone, DateTime InitializedAt, DateOnly InitializedOn)
{
    public static ShopResponse From(ShopInfo info)
    {
        return new ShopResponse(
            info.Shop.Id,
            info.Shop.Name,
            info.Shop.Address,
            info.Shop.Phone,
            info.TimeZoneId,
            DateTime.SpecifyKind(info.Shop.CreatedAt, DateTimeKind.Utc),
            info.InitializedOn);
    }
}
