namespace ShopMate.Business.Auth;

/// <param name="MustChangePassword">The user must change the password before doing anything else.</param>
public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt, int UserId, string Role, bool MustChangePassword);

/// <summary>State of a valid session, checked on every authenticated request.</summary>
public sealed record SessionState(bool MustChangePassword);
