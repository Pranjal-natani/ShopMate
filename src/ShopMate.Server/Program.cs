using ShopMate.Data;
using ShopMate.Server.Extensions;
using ShopMate.Server.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddDataServices(builder.Configuration);
builder.Services.AddSwaggerDocumentation();

var app = builder.Build();

// Configure the HTTP request pipeline.

// Must come first so it wraps every middleware and controller registered after it.
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Swagger is only exposed in Development, not in production.
if (app.Environment.IsDevelopment())
{
    app.UseSwaggerDocumentation();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

// Plain-text "Healthy" (HTTP 200) or "Unhealthy" (HTTP 503). No internal details are returned.
app.MapHealthChecks("/health");

app.Run();
