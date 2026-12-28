using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Shops;
using ShopMate.Server.Contracts.Auth;
using ShopMate.Server.Contracts.Shops;
using ShopMate.Server.Extensions;
using ShopMate.Server.Filters;

namespace ShopMate.Server.Controllers;

/// <summary>
/// Admin setup: initialize the shop, then create the initial Shopkeeper. System-level access: the Admin is
/// the only one who can suspend, restore or reset the Shopkeeper's login. Staff accounts are managed by the
/// Shopkeeper (/api/shop/staff) and customer logins through customer management (/api/customers).
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = UserRoles.Admin)]
[AllowBeforeShopInitialization]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class AdminController(AccountManagementService accountManagement, ShopService shopService) : ControllerBase
{
    /// <summary>
    /// Step 1 of the setup: initializes the single shop. Admin only. Can be done once: a second attempt returns 409.
    /// The shop uses the configured time zone (Shop:TimeZoneId) for all business dates.
    /// </summary>
    /// <response code="201">The shop was initialized.</response>
    /// <response code="400">Invalid shop details.</response>
    /// <response code="409">The shop has already been initialized.</response>
    [HttpPost("shop")]
    [ProducesResponseType<ShopResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> InitializeShop(ShopDetailsRequest request, CancellationToken cancellationToken)
    {
        ShopInfo shop = await shopService.InitializeAsync(
            request.Name, request.Address, request.Phone, User.GetCaller(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ShopResponse.From(shop));
    }

    /// <summary>Changes the shop's name, address and phone. The time zone and initialization date never change. Admin only.</summary>
    /// <response code="200">The shop details were saved.</response>
    /// <response code="400">Invalid shop details.</response>
    /// <response code="404">The shop has not been initialized yet.</response>
    [HttpPut("shop")]
    [ProducesResponseType<ShopResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateShop(ShopDetailsRequest request, CancellationToken cancellationToken)
    {
        ShopInfo shop = await shopService.UpdateDetailsAsync(
            request.Name, request.Address, request.Phone, User.GetCaller(), cancellationToken);
        return Ok(ShopResponse.From(shop));
    }

    /// <summary>
    /// Step 2 of the setup: creates the initial Shopkeeper account. Admin only, once, and only after the shop has
    /// been initialized.
    /// </summary>
    /// <response code="201">The Shopkeeper account was created.</response>
    /// <response code="400">Invalid request, email already in use, or password does not meet the policy.</response>
    /// <response code="409">The shop is not initialized yet, or the initial Shopkeeper already exists.</response>
    [HttpPost("shopkeeper")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateShopkeeper(CreateUserRequest request, CancellationToken cancellationToken)
    {
        UserAccount account = await shopService.CreateInitialShopkeeperAsync(
            request.FullName, request.Email, request.Password, User.GetCaller(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, UserResponse.From(account));
    }

    /// <summary>The Shopkeeper account (no password or other Identity internals). Admin only.</summary>
    /// <response code="404">The initial Shopkeeper has not been created yet.</response>
    [HttpGet("shopkeeper")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetShopkeeper(CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.GetAsync(User.GetCaller(), await ShopkeeperIdAsync(cancellationToken), cancellationToken)));
    }

    /// <summary>
    /// Changes the Shopkeeper's full name and login email. Existing sessions stay valid; the Shopkeeper logs in with
    /// the new email from now on. Admin only.
    /// </summary>
    /// <response code="400">Invalid name or email, or the email belongs to another account.</response>
    /// <response code="404">The initial Shopkeeper has not been created yet.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPut("shopkeeper")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateShopkeeper(UpdateUserProfileRequest request, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.UpdateProfileAsync(
            User.GetCaller(), await ShopkeeperIdAsync(cancellationToken), request.FullName, request.Email, cancellationToken)));
    }

    /// <summary>
    /// Suspends the Shopkeeper's login: it can no longer log in and every token already issued is rejected
    /// immediately. Admin only.
    /// </summary>
    /// <response code="404">The initial Shopkeeper has not been created yet.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("shopkeeper/deactivate")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeactivateShopkeeper(CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.SetActiveAsync(
            User.GetCaller(), await ShopkeeperIdAsync(cancellationToken), false, cancellationToken)));
    }

    /// <summary>Restores the Shopkeeper's login (tokens issued before deactivation stay invalid). Admin only.</summary>
    /// <response code="404">The initial Shopkeeper has not been created yet.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("shopkeeper/activate")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ActivateShopkeeper(CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.SetActiveAsync(
            User.GetCaller(), await ShopkeeperIdAsync(cancellationToken), true, cancellationToken)));
    }

    /// <summary>
    /// Sets a new password for the Shopkeeper (for example a forgotten password). The old password stops working,
    /// every token already issued is rejected, and any lockout is cleared. Admin only.
    /// </summary>
    /// <response code="400">The new password does not meet the policy.</response>
    /// <response code="404">The initial Shopkeeper has not been created yet.</response>
    /// <response code="409">The account was changed by another request at the same time.</response>
    [HttpPost("shopkeeper/reset-password")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResetShopkeeperPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        return Ok(UserResponse.From(await accountManagement.ResetPasswordAsync(
            User.GetCaller(), await ShopkeeperIdAsync(cancellationToken), request.NewPassword, cancellationToken)));
    }

    private Task<int> ShopkeeperIdAsync(CancellationToken cancellationToken)
    {
        return shopService.GetInitialShopkeeperIdAsync(cancellationToken);
    }
}
