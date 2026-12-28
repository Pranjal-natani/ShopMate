using System.ComponentModel.DataAnnotations;

namespace ShopMate.Server.Contracts.Auth;

/// <summary>Password set by an Admin (any managed account) or a Shopkeeper (Staff accounts).</summary>
public sealed class ResetPasswordRequest
{
    /// <summary>At least 8 characters with an upper-case letter, a lower-case letter and a digit.</summary>
    /// <example>NewPassword123</example>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; init; } = string.Empty;
}

/// <summary>The authenticated user changes their own password.</summary>
public sealed class ChangePasswordRequest
{
    /// <example>Password123</example>
    [Required]
    [StringLength(128)]
    public string CurrentPassword { get; init; } = string.Empty;

    /// <summary>At least 8 characters with an upper-case letter, a lower-case letter and a digit.</summary>
    /// <example>NewPassword123</example>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; init; } = string.Empty;
}
