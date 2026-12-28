using System.ComponentModel.DataAnnotations;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Persistence;

namespace ShopMate.Server.Contracts.Customers;

public sealed class CreateCustomerRequest
{
    /// <example>Amit Sharma</example>
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    /// <summary>10 to 15 digits, optionally starting with '+'. Spaces and dashes are removed. May be shared by several customers.</summary>
    /// <example>9876543210</example>
    [Required]
    [StringLength(15)]
    public string Phone { get; init; } = string.Empty;

    /// <summary>Initial credit limit: zero or more, at most 2 decimal places.</summary>
    /// <example>5000</example>
    [Required]
    public decimal? CreditLimit { get; init; }

    /// <summary>The customer's login email (unique among all accounts).</summary>
    /// <example>amit@example.com</example>
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;

    /// <summary>
    /// Initial login password set by the Shopkeeper: at least 8 characters with an upper-case letter, a lower-case
    /// letter and a digit. Stored only as a hash and never returned. The customer can change it after logging in.
    /// </summary>
    /// <example>Welcome123</example>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;
}

public sealed class UpdateCustomerRequest
{
    /// <example>Amit Sharma</example>
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    /// <example>9876543210</example>
    [Required]
    [StringLength(15)]
    public string Phone { get; init; } = string.Empty;
}

public sealed class UpdateCreditLimitRequest
{
    /// <summary>Zero or more, at most 2 decimal places. May be lower than the current outstanding balance.</summary>
    /// <example>7500</example>
    [Required]
    public decimal? CreditLimit { get; init; }
}

public sealed class UpdateCustomerStatusRequest
{
    /// <summary>ACTIVE, BLOCKED or INACTIVE. Only ACTIVE customers can make new credit purchases.</summary>
    /// <example>BLOCKED</example>
    [Required]
    public CustomerStatus? Status { get; init; }
}

/// <param name="CustomerId">Customer id.</param>
/// <param name="Name">Customer name.</param>
/// <param name="Phone">Contact number (digits, optional leading '+').</param>
/// <param name="CreditLimit">Assigned credit limit.</param>
/// <param name="Outstanding">Sum of unpaid amounts of the customer's credit sales.</param>
/// <param name="AvailableCredit">CreditLimit - Outstanding. Negative when the limit was lowered below the outstanding balance.</param>
/// <param name="Status">ACTIVE, BLOCKED or INACTIVE.</param>
/// <param name="HasLoginAccount">Whether the customer can log in to view their account.</param>
/// <param name="CreatedAt">Registration time (UTC).</param>
public sealed record CustomerResponse(
    int CustomerId,
    string Name,
    string Phone,
    decimal CreditLimit,
    decimal Outstanding,
    decimal AvailableCredit,
    CustomerStatus Status,
    bool HasLoginAccount,
    DateTime CreatedAt)
{
    public static CustomerResponse From(Customer customer)
    {
        return new CustomerResponse(
            customer.Id,
            customer.Name,
            customer.Phone,
            customer.CreditLimit,
            customer.OutstandingBalance,
            customer.AvailableCredit,
            customer.Status,
            customer.UserId > 0,
            customer.CreatedAt);
    }
}

/// <summary>GET /api/customers: one page of matching customers, ordered by name then id.</summary>
/// <param name="Page">Page number (1-based).</param>
/// <param name="PageSize">Customers per page.</param>
/// <param name="TotalCount">Number of matching customers.</param>
/// <param name="TotalPages">Number of pages.</param>
/// <param name="Items">Customers of this page.</param>
public sealed record CustomerSearchResponse(int Page, int PageSize, int TotalCount, int TotalPages, IReadOnlyList<CustomerResponse> Items)
{
    public static CustomerSearchResponse From(PagedResult<Customer> result)
    {
        return new CustomerSearchResponse(
            result.Page, result.PageSize, result.TotalCount, result.TotalPages, result.Items.Select(CustomerResponse.From).ToList());
    }
}
