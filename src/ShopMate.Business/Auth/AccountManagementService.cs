using ShopMate.Business.Exceptions;

namespace ShopMate.Business.Auth;

/// <summary>
/// Who may manage which login accounts:
/// <list type="bullet">
/// <item>Admin: the Shopkeeper login only (edit name and email, suspend, restore, reset password).</item>
/// <item>Shopkeeper: Staff logins (edit name and email, block, restore, reset password). Customer logins are reset
/// through customer management.</item>
/// <item>Staff and Customer: none.</item>
/// </list>
/// Admin accounts are never manageable through the API, so nobody can deactivate or reset an Admin (or themselves).
/// Accounts outside the caller's scope are reported as not found. Roles cannot be changed by any operation.
/// </summary>
public sealed class AccountManagementService(IUserAccountService accounts)
{
    public const int MaxListResults = 200;

    public static IReadOnlyList<string> ManageableRoles(Caller caller)
    {
        return caller.Role switch
        {
            UserRoles.Admin => [UserRoles.Shopkeeper],
            UserRoles.Shopkeeper => [UserRoles.Staff],
            _ => []
        };
    }

    /// <param name="role">Optional filter (case-insensitive), for example "STAFF". Must be a role the caller manages.</param>
    public Task<IReadOnlyList<UserAccount>> ListAsync(
        Caller caller, string? role, bool? isActive, string? search, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> manageable = ManageableRoles(caller);
        IReadOnlyList<string> roles = manageable;
        if (!string.IsNullOrWhiteSpace(role))
        {
            string? match = manageable.FirstOrDefault(r => string.Equals(r, role.Trim(), StringComparison.OrdinalIgnoreCase));
            roles = match is null
                ? throw new BusinessException($"Role filter must be one of: {string.Join(", ", manageable.Select(r => r.ToUpperInvariant()))}.")
                : [match];
        }

        string? term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        return accounts.ListAsync(roles, isActive, term, MaxListResults, cancellationToken);
    }

    public async Task<UserAccount> GetAsync(Caller caller, int userId, CancellationToken cancellationToken)
    {
        UserAccount? account = await accounts.GetByIdAsync(userId, cancellationToken);
        if (account is null || account.Id == caller.UserId || !ManageableRoles(caller).Contains(account.Role))
        {
            throw new NotFoundException($"User account {userId} was not found.");
        }

        return account;
    }

    public async Task<UserAccount> SetActiveAsync(Caller caller, int userId, bool isActive, CancellationToken cancellationToken)
    {
        await GetAsync(caller, userId, cancellationToken);
        return await accounts.SetActiveAsync(userId, isActive, caller.UserId, cancellationToken);
    }

    public async Task<UserAccount> UpdateProfileAsync(
        Caller caller, int userId, string fullName, string email, CancellationToken cancellationToken)
    {
        string validName = (fullName ?? string.Empty).Trim();
        if (validName.Length is 0 or > 100)
        {
            throw new BusinessException("Full name is required and must be at most 100 characters.");
        }

        await GetAsync(caller, userId, cancellationToken);
        return await accounts.UpdateProfileAsync(userId, validName, (email ?? string.Empty).Trim(), caller.UserId, cancellationToken);
    }

    public async Task<UserAccount> ResetPasswordAsync(Caller caller, int userId, string newPassword, CancellationToken cancellationToken)
    {
        await GetAsync(caller, userId, cancellationToken);
        // Staff and Shopkeeper resets: the manager hands the new password over directly; no forced change.
        return await accounts.ResetPasswordAsync(userId, newPassword, caller.UserId, requirePasswordChange: false, cancellationToken);
    }

    /// <summary>Any authenticated user may change their own password.</summary>
    public Task ChangeOwnPasswordAsync(Caller caller, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        return accounts.ChangePasswordAsync(caller.UserId, currentPassword, newPassword, cancellationToken);
    }
}
