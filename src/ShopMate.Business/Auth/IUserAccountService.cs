namespace ShopMate.Business.Auth;

public interface IUserAccountService
{
    /// <summary>
    /// Creates a login account with a hashed password and exactly one role.
    /// Admin accounts can never be created this way; the only Admin comes from the bootstrap configuration.
    /// Throws BusinessException when the email is taken or the password does not meet the policy.
    /// </summary>
    /// <param name="mustChangePassword">
    /// True when the password is chosen by someone else on the user's behalf (customer logins created by the
    /// Shopkeeper): the user must change it before doing anything else.
    /// </param>
    Task<UserAccount> CreateAsync(
        string fullName,
        string email,
        string password,
        string role,
        int createdByUserId,
        bool mustChangePassword,
        CancellationToken cancellationToken);

    Task<UserAccount?> GetByIdAsync(int userId, CancellationToken cancellationToken);

    /// <summary>Accounts having one of <paramref name="roles"/>, optionally filtered, ordered by role and name.</summary>
    Task<IReadOnlyList<UserAccount>> ListAsync(
        IReadOnlyCollection<string> roles, bool? isActive, string? search, int maxResults, CancellationToken cancellationToken);

    /// <summary>
    /// Activates or deactivates a login. Deactivation also revokes every token issued so far (security stamp), so a
    /// later reactivation does not revive old tokens. Audited. No change (and no audit entry) if already in that state.
    /// </summary>
    Task<UserAccount> SetActiveAsync(int userId, bool isActive, int actorUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the full name and the login email (which is also the user name). Existing sessions stay valid; the new
    /// email is used from the next login. Audited. Throws BusinessException when the email belongs to another account.
    /// </summary>
    Task<UserAccount> UpdateProfileAsync(int userId, string fullName, string email, int actorUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the password with <paramref name="newPassword"/> (policy-checked), revokes every token issued so far,
    /// and clears any lockout. Audited (never with the password).
    /// </summary>
    /// <param name="requirePasswordChange">Whether the user must change the new password at the next login.</param>
    Task<UserAccount> ResetPasswordAsync(
        int userId, string newPassword, int actorUserId, bool requirePasswordChange, CancellationToken cancellationToken);

    /// <summary>
    /// The user changes their own password. A wrong current password counts as a failed login attempt (lockout).
    /// Revokes every token issued so far and clears <see cref="UserAccount.MustChangePassword"/>. Audited.
    /// </summary>
    Task ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
}
