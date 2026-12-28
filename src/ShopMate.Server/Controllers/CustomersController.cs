using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Ledger;
using ShopMate.Business.Persistence;
using ShopMate.Server.Contracts.Auth;
using ShopMate.Server.Contracts.Customers;
using ShopMate.Server.Contracts.Ledger;
using ShopMate.Server.Extensions;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/customers")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class CustomersController(CustomerService customerService, LedgerService ledgerService) : ControllerBase
{
    /// <summary>
    /// Registers a customer with an initial credit limit and their login (email and initial password), in one
    /// transaction: if any part fails, neither the customer nor the login is created. The password is never returned.
    /// Shopkeeper only. There is no public registration.
    /// </summary>
    /// <response code="201">The customer and their login were created.</response>
    /// <response code="400">Invalid details, email already in use, or the password does not meet the policy.</response>
    [HttpPost]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        Customer customer = await customerService.CreateAsync(
            request.Name, request.Phone, request.CreditLimit!.Value, request.Email, request.Password, User.GetCaller(), cancellationToken);
        return CreatedAtAction(nameof(GetById), new { customerId = customer.Id }, CustomerResponse.From(customer));
    }

    /// <summary>
    /// Searches customers by name or contact number (substring match), ordered by name then id. Without a search
    /// term, lists all customers. Paged. Shopkeeper and Staff.
    /// </summary>
    /// <param name="search">Part of the name or phone number (optional).</param>
    /// <param name="page">Page number, 1 or greater (default 1).</param>
    /// <param name="pageSize">Customers per page, 1 to 100 (default 50).</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="400">Invalid page or pageSize.</response>
    [HttpGet]
    [Authorize(Roles = RoleSets.ShopkeeperOrStaff)]
    [ProducesResponseType<CustomerSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Search(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = CustomerService.DefaultSearchPageSize,
        CancellationToken cancellationToken = default)
    {
        PagedResult<Customer> result = await customerService.SearchAsync(search, page, pageSize, cancellationToken);
        return Ok(CustomerSearchResponse.From(result));
    }

    /// <summary>
    /// Customer details with credit limit, outstanding balance and available credit.
    /// Shopkeeper and Staff can read any customer; a Customer can read only their own record.
    /// </summary>
    [HttpGet("{customerId:int}")]
    [Authorize(Roles = RoleSets.ShopkeeperStaffOrCustomer)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int customerId, CancellationToken cancellationToken)
    {
        Customer customer = await customerService.GetAsync(customerId, User.GetCaller(), cancellationToken);
        return Ok(CustomerResponse.From(customer));
    }

    /// <summary>The authenticated customer's own record (use its customerId for the ledger and dues). Customer only.</summary>
    [HttpGet("me")]
    [Authorize(Roles = UserRoles.Customer)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOwn(CancellationToken cancellationToken)
    {
        return Ok(CustomerResponse.From(await customerService.GetOwnAsync(User.GetCaller(), cancellationToken)));
    }

    /// <summary>
    /// Credit limit, outstanding balance, available credit, itemized purchase history with per-sale balances and
    /// due state, payment history and FIFO allocations. Shopkeeper (any customer) or the Customer (own ledger only).
    /// </summary>
    [HttpGet("{customerId:int}/ledger")]
    [Authorize(Roles = RoleSets.ShopkeeperOrCustomer)]
    [ProducesResponseType<LedgerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLedger(int customerId, CancellationToken cancellationToken)
    {
        CustomerLedger ledger = await ledgerService.GetLedgerAsync(customerId, User.GetCaller(), cancellationToken);
        return Ok(LedgerResponse.From(ledger));
    }

    /// <summary>
    /// Sale-wise due dates and payment status (PAID, UPCOMING, DUE_SOON, OVERDUE).
    /// Shopkeeper (any customer) or the Customer (own dues only).
    /// </summary>
    [HttpGet("{customerId:int}/dues")]
    [Authorize(Roles = RoleSets.ShopkeeperOrCustomer)]
    [ProducesResponseType<DuesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDues(int customerId, CancellationToken cancellationToken)
    {
        CustomerLedger ledger = await ledgerService.GetLedgerAsync(customerId, User.GetCaller(), cancellationToken);
        return Ok(DuesResponse.From(ledger));
    }

    /// <summary>Updates the customer's name and phone. Shopkeeper only.</summary>
    [HttpPut("{customerId:int}")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int customerId, UpdateCustomerRequest request, CancellationToken cancellationToken)
    {
        Customer customer = await customerService.UpdateDetailsAsync(
            customerId, request.Name, request.Phone, User.GetCaller(), cancellationToken);
        return Ok(CustomerResponse.From(customer));
    }

    /// <summary>
    /// Assigns a new credit limit, applied to future credit-sale validation. Shopkeeper only.
    /// The limit may be lower than the outstanding balance; available credit then becomes zero or negative.
    /// </summary>
    [HttpPatch("{customerId:int}/credit-limit")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCreditLimit(
        int customerId, UpdateCreditLimitRequest request, CancellationToken cancellationToken)
    {
        Customer customer = await customerService.UpdateCreditLimitAsync(
            customerId, request.CreditLimit!.Value, User.GetCaller(), cancellationToken);
        return Ok(CustomerResponse.From(customer));
    }

    /// <summary>
    /// The customer's credit-limit history (previous limit, new limit, who changed it and when), newest first.
    /// Shopkeeper only.
    /// </summary>
    /// <param name="customerId">Customer id.</param>
    /// <param name="page">Page number, 1 or greater (default 1).</param>
    /// <param name="pageSize">Entries per page, 1 to 100 (default 20).</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="400">Invalid page or pageSize.</response>
    /// <response code="404">The customer does not exist.</response>
    [HttpGet("{customerId:int}/credit-limit-history")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<CreditLimitHistoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCreditLimitHistory(
        int customerId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = CustomerService.DefaultHistoryPageSize,
        CancellationToken cancellationToken = default)
    {
        var history = await customerService.GetCreditLimitHistoryAsync(customerId, page, pageSize, cancellationToken);
        return Ok(CreditLimitHistoryResponse.From(customerId, history));
    }

    /// <summary>
    /// Blocks (BLOCKED), unblocks (ACTIVE) or deactivates (INACTIVE) a customer. Shopkeeper only.
    /// Only new credit purchases are affected; the customer's login and history remain available.
    /// </summary>
    [HttpPatch("{customerId:int}/status")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateStatus(
        int customerId, UpdateCustomerStatusRequest request, CancellationToken cancellationToken)
    {
        Customer customer = await customerService.ChangeStatusAsync(
            customerId, request.Status!.Value, User.GetCaller(), cancellationToken);
        return Ok(CustomerResponse.From(customer));
    }

    /// <summary>
    /// Sets a new login password for the customer (for example a forgotten password). The old password stops working,
    /// every token already issued is revoked and any lockout is cleared. Shopkeeper only.
    /// </summary>
    /// <response code="204">The password was replaced.</response>
    /// <response code="400">The new password does not meet the policy.</response>
    /// <response code="404">The customer does not exist.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("{customerId:int}/reset-password")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResetLoginPassword(
        int customerId, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await customerService.ResetLoginPasswordAsync(customerId, request.NewPassword, User.GetCaller(), cancellationToken);
        return NoContent();
    }
}
