using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ShopMate.Server.Filters;

/// <summary>Marks controllers or actions that stay available while the user must change their password.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowWhenPasswordChangeRequiredAttribute : Attribute;

/// <summary>
/// First-login password change: a user whose password was set by someone else (a customer registered by the
/// Shopkeeper, or after a Shopkeeper password reset) can only use /api/auth (login, me, change-password, logout)
/// until they choose their own password. Every other API returns 403 with code PASSWORD_CHANGE_REQUIRED.
/// Runs after authentication and authorization.
/// </summary>
public sealed class RequirePasswordChangeFilter : IAsyncActionFilter
{
    /// <summary>Added by the JWT session check (not part of the token) when the account must change its password.</summary>
    public const string ClaimType = "shopmate:password_change_required";

    public const string ErrorCode = "PASSWORD_CHANGE_REQUIRED";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        bool required = context.HttpContext.User.HasClaim(ClaimType, "true");
        if (!required || context.ActionDescriptor.EndpointMetadata.OfType<AllowWhenPasswordChangeRequiredAttribute>().Any())
        {
            await next();
            return;
        }

        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Password change required",
            Detail = "Change the initial password with POST /api/auth/change-password, then log in again.",
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4"
        };
        problem.Extensions["code"] = ErrorCode;
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        context.Result = new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status403Forbidden,
            ContentTypes = { "application/problem+json" }
        };
    }
}
