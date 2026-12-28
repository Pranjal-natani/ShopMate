using Microsoft.AspNetCore.Mvc.Filters;

using ShopMate.Business.Shops;

namespace ShopMate.Server.Filters;

/// <summary>
/// Marks controllers or actions that work before the Admin has initialized the shop: login and account self-service,
/// the Admin setup endpoints and reading the shop details.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowBeforeShopInitializationAttribute : Attribute;

/// <summary>
/// Secure-by-default setup sequence: every other API returns 409 until the shop is initialized. Runs after
/// authentication and authorization, so 401 and 403 still come first.
/// </summary>
public sealed class RequireInitializedShopFilter(ShopService shopService) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<AllowBeforeShopInitializationAttribute>().Any())
        {
            await next();
            return;
        }

        // Throws ConflictException (409 ProblemDetails via ExceptionHandlingMiddleware) when not initialized.
        await shopService.EnsureInitializedAsync(context.HttpContext.RequestAborted);
        await next();
    }
}
