using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Time;

namespace ShopMate.Business.Customers;

public sealed class CustomerService(
    ICustomerRepository customers,
    IUserAccountService userAccounts,
    ICreditLimitHistoryRepository creditLimitHistory,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    public const int DefaultSearchPageSize = 50;
    public const int MaxSearchPageSize = 100;
    public const int DefaultHistoryPageSize = 20;
    public const int MaxHistoryPageSize = 100;
    private const string EntityType = nameof(Customer);

    /// <summary>
    /// Registers a customer together with their login so that they can log in and view their own account.
    /// The Shopkeeper sets the initial password (policy-checked, stored only as a hash, never returned or logged); the
    /// customer can change it after logging in. The login account, the customer record, the first
    /// credit-limit history entry and the audit entries are saved in one transaction: either all exist or none.
    /// </summary>
    public async Task<Customer> CreateAsync(
        string name, string phone, decimal creditLimit, string email, string password, Caller caller,
        CancellationToken cancellationToken)
    {
        string validName = NormalizeName(name);
        string validPhone = NormalizePhone(phone);
        MoneyRules.EnsureValid(creditLimit, "Credit limit", allowZero: true);

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Rejects a duplicate email or weak password before anything else is written.
            // The Shopkeeper chose the password, so the customer must replace it at the first login.
            UserAccount account = await userAccounts.CreateAsync(
                validName, email, password, UserRoles.Customer, caller.UserId, mustChangePassword: true, ct);

            Customer customer = new()
            {
                Name = validName,
                Phone = validPhone,
                CreditLimit = creditLimit,
                OutstandingBalance = 0m,
                Status = CustomerStatus.Active,
                UserId = account.Id,
                CreatedAt = UtcNow(),
                CreatedByUserId = caller.UserId
            };
            customers.Add(customer);
            await unitOfWork.SaveChangesAsync(ct);

            RecordLimitChange(customer.Id, previous: null, creditLimit, caller);
            auditTrail.Record(caller.UserId, "Customer.Created", EntityType, Id(customer),
                new { customer.Name, customer.Phone, customer.CreditLimit, LoginUserId = account.Id, LoginEmail = account.Email });
            await unitOfWork.SaveChangesAsync(ct);
            return customer;
        }, cancellationToken);
    }

    /// <summary>
    /// Sets a new password for the customer's login (for example when the customer forgot it). Every token issued so
    /// far is revoked and any lockout is cleared. Audited as User.PasswordReset (never with the password).
    /// </summary>
    public async Task ResetLoginPasswordAsync(int customerId, string newPassword, Caller caller, CancellationToken cancellationToken)
    {
        Customer customer = await FindAsync(customerId, cancellationToken);
        // As at registration, the Shopkeeper knows this password: the customer must replace it at the next login.
        await userAccounts.ResetPasswordAsync(customer.UserId, newPassword, caller.UserId, requirePasswordChange: true, cancellationToken);
    }

    public Task<PagedResult<Customer>> SearchAsync(string? term, int page, int pageSize, CancellationToken cancellationToken)
    {
        EnsureValidPage(page, pageSize, MaxSearchPageSize);
        string? trimmed = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
        return customers.SearchAsync(trimmed, page, pageSize, cancellationToken);
    }

    /// <summary>Customers may only read their own record; for anyone else it does not exist.</summary>
    public async Task<Customer> GetAsync(int customerId, Caller caller, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || (caller.IsCustomer && customer.UserId != caller.UserId))
        {
            throw new NotFoundException($"Customer {customerId} was not found.");
        }

        return customer;
    }

    public async Task<Customer> GetOwnAsync(Caller caller, CancellationToken cancellationToken)
    {
        return await customers.GetByUserIdAsync(caller.UserId, cancellationToken)
            ?? throw new NotFoundException("No customer record is linked to this login.");
    }

    public async Task<Customer> UpdateDetailsAsync(
        int customerId, string name, string phone, Caller caller, CancellationToken cancellationToken)
    {
        string validName = NormalizeName(name);
        string validPhone = NormalizePhone(phone);
        Customer customer = await FindAsync(customerId, cancellationToken);

        var before = new { customer.Name, customer.Phone };
        customer.Name = validName;
        customer.Phone = validPhone;
        customer.UpdatedAt = UtcNow();

        auditTrail.Record(caller.UserId, "Customer.Updated", EntityType, Id(customer),
            new { Before = before, After = new { customer.Name, customer.Phone } });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return customer;
    }

    /// <summary>
    /// The limit may be set below the current outstanding balance: available credit then becomes zero or
    /// negative and new credit sales are rejected until payments bring it back up. The new limit, its history entry
    /// and the audit entry are written by one SaveChanges (one transaction), protected by the customer's row version:
    /// either all are saved or none. Setting the same limit again changes nothing and records nothing.
    /// </summary>
    public async Task<Customer> UpdateCreditLimitAsync(
        int customerId, decimal creditLimit, Caller caller, CancellationToken cancellationToken)
    {
        MoneyRules.EnsureValid(creditLimit, "Credit limit", allowZero: true);
        Customer customer = await FindAsync(customerId, cancellationToken);

        decimal previous = customer.CreditLimit;
        if (previous == creditLimit)
        {
            return customer;
        }

        customer.CreditLimit = creditLimit;
        customer.UpdatedAt = UtcNow();

        RecordLimitChange(customer.Id, previous, creditLimit, caller);
        auditTrail.Record(caller.UserId, "Customer.CreditLimitChanged", EntityType, Id(customer),
            new { PreviousLimit = previous, NewLimit = creditLimit, customer.OutstandingBalance });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return customer;
    }

    public async Task<PagedResult<CreditLimitChange>> GetCreditLimitHistoryAsync(
        int customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        EnsureValidPage(page, pageSize, MaxHistoryPageSize);
        await FindAsync(customerId, cancellationToken);
        return await creditLimitHistory.ListForCustomerAsync(customerId, page, pageSize, cancellationToken);
    }

    private static void EnsureValidPage(int page, int pageSize, int maxPageSize)
    {
        if (page < 1)
        {
            throw new BusinessException("page must be 1 or greater.");
        }

        if (pageSize < 1 || pageSize > maxPageSize)
        {
            throw new BusinessException($"pageSize must be between 1 and {maxPageSize}.");
        }
    }

    private void RecordLimitChange(int customerId, decimal? previous, decimal newLimit, Caller caller)
    {
        creditLimitHistory.Add(new CreditLimitHistory
        {
            CustomerId = customerId,
            PreviousCreditLimit = previous,
            NewCreditLimit = newLimit,
            ChangedByUserId = caller.UserId,
            ChangedAt = UtcNow()
        });
    }

    /// <summary>
    /// Blocks, unblocks (back to Active) or deactivates a customer. Only affects new credit purchases;
    /// the customer's login account and access to their history are not changed.
    /// </summary>
    public async Task<Customer> ChangeStatusAsync(
        int customerId, CustomerStatus status, Caller caller, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(status))
        {
            throw new BusinessException("Unknown customer status.");
        }

        Customer customer = await FindAsync(customerId, cancellationToken);
        if (customer.Status == status)
        {
            return customer;
        }

        CustomerStatus previous = customer.Status;
        customer.Status = status;
        customer.UpdatedAt = UtcNow();

        auditTrail.Record(caller.UserId, "Customer.StatusChanged", EntityType, Id(customer),
            new { Previous = previous.ToString(), New = status.ToString() });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return customer;
    }

    private async Task<Customer> FindAsync(int customerId, CancellationToken cancellationToken)
    {
        return await customers.GetByIdAsync(customerId, cancellationToken)
            ?? throw new NotFoundException($"Customer {customerId} was not found.");
    }

    private static string NormalizeName(string name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > 100)
        {
            throw new BusinessException("Customer name is required and must be at most 100 characters.");
        }

        return trimmed;
    }

    private static string NormalizePhone(string phone)
    {
        return PhoneRules.Normalize(phone);
    }

    private DateTime UtcNow()
    {
        return clock.UtcNow;
    }

    private static string Id(Customer customer)
    {
        return customer.Id.ToString(CultureInfo.InvariantCulture);
    }
}
