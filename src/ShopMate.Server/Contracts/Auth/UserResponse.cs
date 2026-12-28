using ShopMate.Business.Auth;

namespace ShopMate.Server.Contracts.Auth;

/// <summary>Public view of a login account. Never includes password hashes or other Identity internals.</summary>
/// <param name="Id">User id.</param>
/// <param name="FullName">Full name.</param>
/// <param name="Email">Login email.</param>
/// <param name="Role">ADMIN, SHOPKEEPER, STAFF or CUSTOMER.</param>
/// <param name="IsActive">Whether the account may log in.</param>
/// <param name="CreatedAt">Creation time (UTC).</param>
/// <param name="IsLockedOut">True while locked after too many failed logins (a password reset clears it).</param>
/// <param name="MustChangePassword">True until the user replaces a password that someone else set.</param>
public sealed record UserResponse(
    int Id, string FullName, string Email, string Role, bool IsActive, DateTime CreatedAt, bool IsLockedOut, bool MustChangePassword)
{
    public static UserResponse From(UserAccount account)
    {
        return new UserResponse(
            account.Id,
            account.FullName,
            account.Email,
            account.Role.ToUpperInvariant(),
            account.IsActive,
            account.CreatedAt,
            account.IsLockedOut,
            account.MustChangePassword);
    }
}
