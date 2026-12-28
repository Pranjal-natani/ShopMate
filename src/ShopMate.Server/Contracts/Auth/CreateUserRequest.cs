using System.ComponentModel.DataAnnotations;

namespace ShopMate.Server.Contracts.Auth;

/// <summary>Changes an account's full name and login email.</summary>
public sealed class UpdateUserProfileRequest
{
    /// <example>Ravi Kumar</example>
    [Required]
    [StringLength(100)]
    public string FullName { get; init; } = string.Empty;

    /// <example>shopkeeper@example.com</example>
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;
}

/// <summary>Creates a Shopkeeper or Staff login account.</summary>
public sealed class CreateUserRequest
{
    /// <example>Ravi Kumar</example>
    [Required]
    [StringLength(100)]
    public string FullName { get; init; } = string.Empty;

    /// <example>staff@example.com</example>
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;

    /// <summary>At least 8 characters with an upper-case letter, a lower-case letter and a digit.</summary>
    /// <example>Password123</example>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;
}
