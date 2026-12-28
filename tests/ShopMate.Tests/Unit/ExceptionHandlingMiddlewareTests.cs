using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using ShopMate.Business.Exceptions;
using ShopMate.Server.Middleware;

namespace ShopMate.Tests.Unit;

public class ExceptionHandlingMiddlewareTests
{
    [Theory]
    [InlineData(StatusCodes.Status400BadRequest)]
    [InlineData(StatusCodes.Status408RequestTimeout)]
    [InlineData(StatusCodes.Status413PayloadTooLarge)]
    public async Task Kestrel_request_errors_keep_their_client_error_status(int status)
    {
        (int code, JsonElement body) = await InvokeAsync(new BadHttpRequestException("Request body too large.", status), "Production");

        Assert.Equal(status, code);
        Assert.Equal(status, body.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData(typeof(BusinessException), 400)]
    [InlineData(typeof(NotFoundException), 404)]
    [InlineData(typeof(ConflictException), 409)]
    public async Task Expected_exceptions_map_to_their_status(Type exceptionType, int status)
    {
        Exception exception = (Exception)Activator.CreateInstance(exceptionType, "user-safe message")!;

        (int code, JsonElement body) = await InvokeAsync(exception, "Production");

        Assert.Equal(status, code);
        Assert.Equal("user-safe message", body.GetProperty("detail").GetString());
        Assert.True(body.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Unexpected_errors_hide_details_outside_development()
    {
        InvalidOperationException secret = new("SELECT * FROM secret_table; connection=Server=db;Password=hunter2");

        (int production, JsonElement productionBody) = await InvokeAsync(secret, "Production");
        (_, JsonElement developmentBody) = await InvokeAsync(secret, "Development");

        Assert.Equal(500, production);
        string detail = productionBody.GetProperty("detail").GetString()!;
        Assert.DoesNotContain("secret_table", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", productionBody.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("secret_table", developmentBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    private static async Task<(int Status, JsonElement Body)> InvokeAsync(Exception exception, string environment)
    {
        Mock<IHostEnvironment> host = new();
        host.SetupGet(h => h.EnvironmentName).Returns(environment);
        ExceptionHandlingMiddleware middleware = new(
            _ => throw exception, NullLogger<ExceptionHandlingMiddleware>.Instance, host.Object);

        DefaultHttpContext context = new();
        context.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using JsonDocument document = await JsonDocument.ParseAsync(context.Response.Body);
        return (context.Response.StatusCode, document.RootElement.Clone());
    }
}
