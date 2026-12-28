using ShopMate.Business.Auth;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;

namespace ShopMate.Business.Customers;

/// <summary>Data isolation rule: a Customer may only access data belonging to their own customer record.</summary>
internal static class CustomerAccess
{
    public static async Task EnsureCanAccessAsync(
        this ICustomerRepository customers, int customerId, Caller caller, CancellationToken cancellationToken)
    {
        if (!caller.IsCustomer)
        {
            return;
        }

        var own = await customers.GetByUserIdAsync(caller.UserId, cancellationToken);
        if (own is null || own.Id != customerId)
        {
            // Not found rather than forbidden, so customers cannot discover which ids exist.
            throw new NotFoundException($"Customer {customerId} was not found.");
        }
    }
}
