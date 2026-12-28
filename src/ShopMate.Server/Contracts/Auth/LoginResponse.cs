namespace ShopMate.Server.Contracts.Auth;

/// <param name="AccessToken">JWT to send as "Authorization: Bearer {accessToken}".</param>
/// <param name="TokenType">Always "Bearer".</param>
/// <param name="ExpiresAt">UTC time after which the token is rejected.</param>
/// <param name="Role">ADMIN, SHOPKEEPER, STAFF or CUSTOMER.</param>
/// <param name="MustChangePassword">
/// True when the password was set by someone else (first customer login, or after a Shopkeeper reset): the client
/// must call POST /api/auth/change-password before anything else (other APIs return 403 PASSWORD_CHANGE_REQUIRED),
/// then log in again with the new password.
/// </param>
public sealed record LoginResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, string Role, bool MustChangePassword);
