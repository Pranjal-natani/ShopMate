using System.ComponentModel.DataAnnotations;

namespace ShopMate.Server.Contracts.Auth;

public sealed class LoginRequest
{
    /// <example>owner@example.com</example>
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;

    /// <example>Password123</example>
    [Required]
    [StringLength(128)]
    public string Password { get; init; } = string.Empty;
}
