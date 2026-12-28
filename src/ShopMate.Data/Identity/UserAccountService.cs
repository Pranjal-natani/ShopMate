using System.Globalization;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ShopMate.Business.Auth;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Identity;

internal sealed class UserAccountService(
    UserManager<ApplicationUser> userManager,
    ShopMateDbContext dbContext,
    IUnitOfWork unitOfWork,
    IAuditTrail auditTrail,
    TimeProvider timeProvider,
    ILogger<UserAccountService> logger) : IUserAccountService
{
    private const string DuplicateEmailMessage = "An account with this email already exists.";
    private const string EntityType = "User";

    public async Task<UserAccount> CreateAsync(
        string fullName,
        string email,
        string password,
        string role,
        int createdByUserId,
        bool mustChangePassword,
        CancellationToken cancellationToken)
    {
        // Admin accounts come only from the bootstrap configuration; nothing else may create one.
        if (role == UserRoles.Admin || !UserRoles.All.Contains(role))
        {
            throw new ArgumentException($"Accounts with role '{role}' cannot be created through this service.", nameof(role));
        }

        string trimmedEmail = email.Trim();
        ApplicationUser user = new()
        {
            // Email doubles as the Identity user name.
            UserName = trimmedEmail,
            Email = trimmedEmail,
            FullName = fullName.Trim(),
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
            CreatedByUserId = createdByUserId,
            MustChangePassword = mustChangePassword
        };

        // The user row, its role and the audit entry are saved together or not at all.
        // Joins the caller's transaction when there is one (for example customer login creation).
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            IdentityResult created;
            try
            {
                // Validates the password policy and stores only the password hash.
                created = await userManager.CreateAsync(user, password);
            }
            catch (DbUpdateException exception) when (DbExceptionClassifier.IsUniqueViolation(exception, out _))
            {
                // Two requests passed Identity's duplicate check at the same moment; the unique
                // EmailIndex / UserNameIndex rejected the second one.
                throw new BusinessException(DuplicateEmailMessage, exception);
            }

            if (!created.Succeeded)
            {
                throw new BusinessException(DescribeErrors(created));
            }

            IdentityResult roleAdded = await userManager.AddToRoleAsync(user, role);
            if (!roleAdded.Succeeded)
            {
                throw new InvalidOperationException($"Could not assign role '{role}': {DescribeErrors(roleAdded)}");
            }

            auditTrail.Record(createdByUserId, "User.Created", EntityType, Id(user), new { user.Email, Role = role });
            await unitOfWork.SaveChangesAsync(ct);
            return ToAccount(user, role);
        }, cancellationToken);
    }

    public async Task<UserAccount?> GetByIdAsync(int userId, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await userManager.FindByIdAsync(Id(userId));
        return user is null ? null : ToAccount(user, await RoleOfAsync(user));
    }

    public async Task<IReadOnlyList<UserAccount>> ListAsync(
        IReadOnlyCollection<string> roles, bool? isActive, string? search, int maxResults, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        var query =
            from user in dbContext.Users.AsNoTracking()
            join userRole in dbContext.UserRoles on user.Id equals userRole.UserId
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            where roles.Contains(role.Name!)
            select new { User = user, Role = role.Name! };

        if (isActive is not null)
        {
            query = query.Where(x => x.User.IsActive == isActive);
        }

        if (search is not null)
        {
            query = query.Where(x => x.User.FullName.Contains(search) || x.User.Email!.Contains(search));
        }

        var rows = await query
            .OrderBy(x => x.Role)
            .ThenBy(x => x.User.FullName)
            .ThenBy(x => x.User.Id)
            .Take(maxResults)
            .ToListAsync(cancellationToken);

        return rows.Select(x => ToAccount(x.User, x.Role, now)).ToList();
    }

    public async Task<UserAccount> SetActiveAsync(int userId, bool isActive, int actorUserId, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ApplicationUser user = await FindAsync(userId);
            string role = await RoleOfAsync(user);
            if (user.IsActive == isActive)
            {
                return ToAccount(user, role);
            }

            user.IsActive = isActive;
            // Deactivation rotates the security stamp: every existing token is rejected immediately and stays
            // invalid even if the account is reactivated later.
            Ensure(isActive ? await userManager.UpdateAsync(user) : await userManager.UpdateSecurityStampAsync(user));

            auditTrail.Record(actorUserId, isActive ? "User.Activated" : "User.Deactivated", EntityType, Id(user),
                new { user.Email, Role = role });
            await unitOfWork.SaveChangesAsync(ct);
            return ToAccount(user, role);
        }, cancellationToken);
    }

    public async Task<UserAccount> UpdateProfileAsync(
        int userId, string fullName, string email, int actorUserId, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ApplicationUser user = await FindAsync(userId);
            string role = await RoleOfAsync(user);
            var before = new { user.FullName, user.Email };

            user.FullName = fullName;
            user.Email = email;
            user.UserName = email;
            IdentityResult updated;
            try
            {
                // Validates the email and its uniqueness and updates the normalized email and user name.
                updated = await userManager.UpdateAsync(user);
            }
            catch (DbUpdateException exception) when (DbExceptionClassifier.IsUniqueViolation(exception, out _))
            {
                throw new BusinessException(DuplicateEmailMessage, exception);
            }

            if (!updated.Succeeded)
            {
                throw IsConcurrencyFailure(updated) ? AccountChangedConflict() : new BusinessException(DescribeErrors(updated));
            }

            auditTrail.Record(actorUserId, "User.ProfileUpdated", EntityType, Id(user),
                new { Before = before, After = new { user.FullName, user.Email }, Role = role });
            await unitOfWork.SaveChangesAsync(ct);
            return ToAccount(user, role);
        }, cancellationToken);
    }

    public async Task<UserAccount> ResetPasswordAsync(
        int userId, string newPassword, int actorUserId, bool requirePasswordChange, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ApplicationUser user = await FindAsync(userId);
            await EnsurePasswordMeetsPolicyAsync(user, newPassword);

            if (await userManager.HasPasswordAsync(user))
            {
                Ensure(await userManager.RemovePasswordAsync(user));
            }

            // Saved by the next Identity update below, in this transaction.
            user.MustChangePassword = requirePasswordChange;
            Ensure(await userManager.AddPasswordAsync(user, newPassword));
            // Revoke every token issued with the old password and clear a lockout caused by failed attempts.
            Ensure(await userManager.UpdateSecurityStampAsync(user));
            Ensure(await userManager.SetLockoutEndDateAsync(user, null));
            Ensure(await userManager.ResetAccessFailedCountAsync(user));

            string role = await RoleOfAsync(user);
            auditTrail.Record(actorUserId, "User.PasswordReset", EntityType, Id(user), new { user.Email, Role = role });
            await unitOfWork.SaveChangesAsync(ct);
            return ToAccount(user, role);
        }, cancellationToken);
    }

    public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        ApplicationUser user = await FindAsync(userId);
        if (await userManager.IsLockedOutAsync(user))
        {
            throw new BusinessException("The account is temporarily locked after too many failed attempts. Try again later.");
        }

        if (!await userManager.CheckPasswordAsync(user, currentPassword))
        {
            // Saved outside the transaction below on purpose: a wrong current password counts towards lockout.
            await FailedAttemptCounter.RecordAsync(userManager, dbContext, user, logger);
            throw new BusinessException("The current password is incorrect.");
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // ChangePasswordAsync validates the policy, stores the new hash and rotates the security stamp.
            IdentityResult changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
            if (!changed.Succeeded)
            {
                // A concurrent change to the account is a conflict like in every other account operation;
                // anything else (password policy) is a business error with Identity's user-safe description.
                if (IsConcurrencyFailure(changed))
                {
                    throw AccountChangedConflict();
                }

                throw new BusinessException(DescribeErrors(changed));
            }

            // The user now has a password of their own choosing; saved by the Identity update below.
            bool wasRequired = user.MustChangePassword;
            user.MustChangePassword = false;
            Ensure(await userManager.UpdateAsync(user));
            Ensure(await userManager.ResetAccessFailedCountAsync(user));
            auditTrail.Record(user.Id, "User.PasswordChanged", EntityType, Id(user), new { user.Email, InitialPasswordReplaced = wasRequired });
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
    }

    private async Task<ApplicationUser> FindAsync(int userId)
    {
        return await userManager.FindByIdAsync(Id(userId))
            ?? throw new NotFoundException($"User account {userId} was not found.");
    }

    private async Task<string> RoleOfAsync(ApplicationUser user)
    {
        return (await userManager.GetRolesAsync(user)).FirstOrDefault() ?? string.Empty;
    }

    private async Task EnsurePasswordMeetsPolicyAsync(ApplicationUser user, string password)
    {
        List<IdentityError> errors = [];
        foreach (IPasswordValidator<ApplicationUser> validator in userManager.PasswordValidators)
        {
            IdentityResult result = await validator.ValidateAsync(userManager, user, password);
            errors.AddRange(result.Errors);
        }

        if (errors.Count > 0)
        {
            throw new BusinessException(string.Join(" ", errors.Select(e => e.Description)));
        }
    }

    /// <summary>
    /// Identity's optimistic concurrency failure (ConcurrencyStamp) is a conflict; any other failure of these
    /// internal operations is unexpected.
    /// </summary>
    private static void Ensure(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (IsConcurrencyFailure(result))
        {
            throw AccountChangedConflict();
        }

        throw new InvalidOperationException("Identity operation failed: " + DescribeErrors(result));
    }

    private static bool IsConcurrencyFailure(IdentityResult result)
    {
        return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));
    }

    private static ConflictException AccountChangedConflict()
    {
        return new ConflictException("The account was changed by another request. Reload it and try again.");
    }

    private UserAccount ToAccount(ApplicationUser user, string role)
    {
        return ToAccount(user, role, timeProvider.GetUtcNow());
    }

    private static UserAccount ToAccount(ApplicationUser user, string role, DateTimeOffset now)
    {
        return new UserAccount(
            user.Id, user.FullName, user.Email ?? string.Empty, role, user.IsActive, user.CreatedAt,
            IsLockedOut: user.LockoutEnd is { } end && end > now,
            MustChangePassword: user.MustChangePassword);
    }

    private static string Id(ApplicationUser user)
    {
        return Id(user.Id);
    }

    private static string Id(int id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static string DescribeErrors(IdentityResult result)
    {
        // The email doubles as the user name, so a duplicate produces two errors; report it once.
        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return DuplicateEmailMessage;
        }

        // Identity's descriptions are user-safe (for example the password policy rules); they never contain the password.
        return string.Join(" ", result.Errors.Select(e => e.Description));
    }
}
