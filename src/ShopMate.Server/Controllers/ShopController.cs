using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Shops;
using ShopMate.Server.Contracts.Auth;
using ShopMate.Server.Contracts.Shops;
using ShopMate.Server.Extensions;
using ShopMate.Server.Filters;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/shop")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public class ShopController(
    IUserAccountService userAccountService,
    AccountManagementService accountManagement,
    ShopService shopService) : ControllerBase
{
    /// <summary>Staff accounts, ordered by name (max 200). Shopkeeper only.</summary>
    /// <param name="isActive">Optional: only active (true) or deactivated (false) Staff.</param>
    /// <param name="search">Optional: part of the name or email.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    [HttpGet("staff")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<IReadOnlyList<UserResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListStaff([FromQuery] bool? isActive, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserAccount> staff = await accountManagement.ListAsync(
            User.GetCaller(), UserRoles.Staff, isActive, search, cancellationToken);
        return Ok(staff.Select(UserResponse.From).ToList());
    }

    /// <summary>One Staff account. Shopkeeper only.</summary>
    /// <response code="404">No such Staff account.</response>
    [HttpGet("staff/{userId:int}")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStaff(int userId, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.GetAsync(User.GetCaller(), userId, cancellationToken)));
    }

    /// <summary>
    /// Changes a Staff member's full name and login email. Existing sessions stay valid; the new email is used from
    /// the next login. Shopkeeper only.
    /// </summary>
    /// <response code="400">Invalid name or email, or the email belongs to another account.</response>
    /// <response code="404">No such Staff account.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPut("staff/{userId:int}")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateStaff(int userId, UpdateUserProfileRequest request, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.UpdateProfileAsync(
            User.GetCaller(), userId, request.FullName, request.Email, cancellationToken)));
    }

    /// <summary>
    /// Deactivates a Staff account: it can no longer log in and every token already issued is rejected immediately.
    /// Shopkeeper only.
    /// </summary>
    /// <response code="404">No such Staff account.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("staff/{userId:int}/deactivate")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeactivateStaff(int userId, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.SetActiveAsync(User.GetCaller(), userId, false, cancellationToken)));
    }

    /// <summary>Reactivates a Staff account (tokens issued before deactivation stay invalid). Shopkeeper only.</summary>
    /// <response code="404">No such Staff account.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("staff/{userId:int}/activate")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ActivateStaff(int userId, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.SetActiveAsync(User.GetCaller(), userId, true, cancellationToken)));
    }

    /// <summary>
    /// Sets a new password for a Staff account. The old password stops working, every token already issued is
    /// rejected, and any lockout is cleared. Shopkeeper only.
    /// </summary>
    /// <response code="400">The new password does not meet the policy.</response>
    /// <response code="404">No such Staff account.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("staff/{userId:int}/reset-password")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResetStaffPassword(int userId, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.ResetPasswordAsync(
            User.GetCaller(), userId, request.NewPassword, cancellationToken)));
    }

    /// <summary>The shop's details and configured time zone. Any authenticated user.</summary>
    /// <response code="200">The shop details.</response>
    /// <response code="404">The Admin has not initialized the shop yet.</response>
    [HttpGet]
    [Authorize]
    [AllowBeforeShopInitialization]
    [ProducesResponseType<ShopResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        return Ok(ShopResponse.From(await shopService.GetAsync(cancellationToken)));
    }

    /// <summary>Creates a Staff account. Shopkeeper only.</summary>
    /// <response code="201">The Staff account was created.</response>
    /// <response code="400">Invalid request, email already in use, or password does not meet the policy.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">The caller is not a Shopkeeper.</response>
    [HttpPost("staff")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateStaff(CreateUserRequest request, CancellationToken cancellationToken)
    {
        UserAccount account = await userAccountService.CreateAsync(
            request.FullName, request.Email, request.Password, UserRoles.Staff, User.GetUserId(), mustChangePassword: false, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, UserResponse.From(account));
    }
}
