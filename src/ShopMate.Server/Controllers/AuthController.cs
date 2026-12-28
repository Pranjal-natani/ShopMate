using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Server.Contracts.Auth;
using ShopMate.Server.Extensions;
using ShopMate.Server.Filters;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/auth")]
[AllowBeforeShopInitialization]
[AllowWhenPasswordChangeRequired]
public class AuthController(
    IAuthService authService,
    IUserAccountService userAccountService,
    AccountManagementService accountManagement) : ControllerBase
{
    /// <summary>
    /// Changes the authenticated user's own password. Every token issued so far (including the one used for this
    /// call) is revoked, so the client must log in again with the new password. A wrong current password counts
    /// as a failed login attempt.
    /// </summary>
    /// <response code="204">Password changed; log in again.</response>
    /// <response code="400">Wrong current password, the new password does not meet the policy, or the account is locked.</response>
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        await accountManagement.ChangeOwnPasswordAsync(User.GetCaller(), request.CurrentPassword, request.NewPassword, cancellationToken);
        return NoContent();
    }

    /// <summary>Logs in with email and password and returns a JWT access token.</summary>
    /// <response code="200">Login succeeded.</response>
    /// <response code="400">The request is invalid (for example a missing email).</response>
    /// <response code="401">Invalid email or password. The same response is returned for inactive or locked accounts.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        LoginResult? result = await authService.LoginAsync(request.Email, request.Password, cancellationToken);
        if (result is null)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Login failed",
                detail: "Invalid email or password.");
        }

        return Ok(new LoginResponse(
            result.AccessToken, "Bearer", result.ExpiresAt, result.Role.ToUpperInvariant(), result.MustChangePassword));
    }

    /// <summary>
    /// Logs out by revoking every access token issued to the current user (all devices).
    /// The client should also discard its stored token.
    /// </summary>
    /// <response code="204">All of the user's tokens are now rejected.</response>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(User.GetUserId(), cancellationToken);
        return NoContent();
    }

    /// <summary>Returns the account of the authenticated user.</summary>
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        UserAccount? account = await userAccountService.GetByIdAsync(User.GetUserId(), cancellationToken);
        return account is null ? Unauthorized() : Ok(UserResponse.From(account));
    }
}
