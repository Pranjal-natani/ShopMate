namespace ShopMate.Business.Auth;

/// <summary>
/// Safe view of a login account. Deliberately contains no password hash, security stamp
/// or other sensitive Identity fields.
/// </summary>
/// <param name="IsLockedOut">True while the account is locked after too many failed logins.</param>
public sealed record UserAccount(
    int Id, string FullName, string Email, string Role, bool IsActive, DateTime CreatedAt, bool IsLockedOut = false,
    bool MustChangePassword = false);
