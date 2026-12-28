namespace ShopMate.Business.Auth;

public interface IAuthService
{
    /// <summary>
    /// Verifies the credentials and issues an access token.
    /// Returns null for every failure (unknown email, wrong password, inactive or locked account),
    /// so callers cannot tell which one occurred.
    /// </summary>
    Task<LoginResult?> LoginAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Revokes every access token issued to the user so far.</summary>
    Task LogoutAsync(int userId, CancellationToken cancellationToken);

    /// <summary>
    /// Checked on every authenticated request: the user still exists, is active, and the token was
    /// issued after the last logout (security stamp matches). Null when the session is not valid; otherwise the
    /// current state of the account (read from the database, so a password change takes effect immediately).
    /// </summary>
    Task<SessionState?> GetSessionAsync(int userId, string securityStampHash, CancellationToken cancellationToken);
}
