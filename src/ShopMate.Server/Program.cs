using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.HttpOverrides;

using ShopMate.Data;
using ShopMate.Data.Identity;
using ShopMate.Server.Extensions;
using ShopMate.Server.Filters;
using ShopMate.Server.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Every API except setup, authentication and GET /api/shop requires an initialized shop (409 otherwise).
// A user who must change their initial password can only use /api/auth until they do (403 otherwise).
builder.Services.AddControllers(options =>
{
    options.Filters.Add<RequireInitializedShopFilter>();
    options.Filters.Add<RequirePasswordChangeFilter>();
}).AddJsonOptions(options =>
{
    // Enums travel as upper-case strings ("ACTIVE", "UPI", "PARTIALLY_PAID").
    // Numeric enum values are rejected so that clients cannot send undefined values.
    options.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false));
});
// Lets empty 4xx responses (for example 401/403 from authentication) carry a ProblemDetails body.
builder.Services.AddProblemDetails();
builder.Services.AddDataServices(builder.Configuration);
builder.Services.AddJwtAuthentication();
builder.Services.AddSwaggerDocumentation();

builder.Services.AddBusinessServices(builder.Configuration);

// Outside Development, browsers are told to use HTTPS only for this host for one year.
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = false;
    options.Preload = false;
});

// Behind a TLS-terminating reverse proxy (IIS, nginx) the app must see the original scheme, otherwise HTTPS
// redirection and HSTS do not work. Only proxies on this machine (loopback, the default KnownProxies) are trusted,
// so clients cannot spoof these headers. Other proxy addresses are configured in code here if needed.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

var app = builder.Build();

// Creates the roles and, if configured and none exists yet, the Admin account.
await app.Services.InitializeIdentityAsync();

// Must come first so it wraps every middleware and controller registered after it.
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseForwardedHeaders();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwaggerDocumentation();
}
else
{
    // Strict-Transport-Security header on HTTPS responses (not sent for localhost).
    app.UseHsts();
}

// Redirects HTTP to HTTPS when an HTTPS port is configured (ASPNETCORE_HTTPS_PORTS or the https launch profile).
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

// The fallback policy requires a valid token for every endpoint not marked [AllowAnonymous].
app.MapControllers();

// Plain-text "Healthy" (HTTP 200) or "Unhealthy" (HTTP 503). No internal details are returned.
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();

// Makes the implicit Program class visible to the integration tests (WebApplicationFactory<Program>).
public partial class Program;
