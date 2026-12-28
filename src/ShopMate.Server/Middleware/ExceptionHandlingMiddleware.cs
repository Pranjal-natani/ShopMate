using Microsoft.AspNetCore.Mvc;
using ShopMate.Business.Exceptions;

namespace ShopMate.Server.Middleware;

/// <summary>
/// Catches exceptions thrown anywhere further down the request pipeline (controllers, services, EF Core)
/// and turns them into a consistent ProblemDetails JSON response.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client closed the connection. Nobody is waiting for a response, and this is not an error.
            _logger.LogInformation("Request was cancelled by the client: {Method} {Path}",
                context.Request.Method, context.Request.Path);
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            // Once the response has started its status and body can no longer change, so the exception propagates.
            await WriteProblemDetailsAsync(context, exception);
        }
    }

    private async Task WriteProblemDetailsAsync(HttpContext context, Exception exception)
    {
        var problem = exception switch
        {
            BusinessException businessException => CreateBusinessProblem(context, businessException),
            NotFoundException notFound => CreateExpectedProblem(
                context, notFound, StatusCodes.Status404NotFound, "Not found",
                "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5"),
            ConflictException conflict => CreateExpectedProblem(
                context, conflict, StatusCodes.Status409Conflict, "Conflict",
                "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10"),
            // Kestrel rejected the request itself (for example a body over the size limit or a malformed body):
            // a client error (400, 408, 413, ...), not a server failure.
            BadHttpRequestException badRequest => CreateExpectedProblem(
                context, badRequest, badRequest.StatusCode, "Bad request",
                "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5"),
            _ => CreateUnexpectedProblem(context, exception)
        };

        // The traceId lets a user report a problem and lets us find the matching log entry.
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = problem.Status!.Value;
        await context.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json");
    }

    private ProblemDetails CreateBusinessProblem(HttpContext context, BusinessException exception)
    {
        // Expected situation: log a warning without a stack trace.
        _logger.LogWarning("Business rule violation on {Method} {Path}: {Message}",
            context.Request.Method, context.Request.Path, exception.Message);

        return new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Business rule violation",
            Detail = exception.Message, // Written for the user, safe to expose.
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1"
        };
    }

    private ProblemDetails CreateExpectedProblem(HttpContext context, Exception exception, int status, string title, string type)
    {
        // Expected situation (missing record, concurrent change): no stack trace needed. The message is user-safe.
        _logger.LogInformation("{Title} on {Method} {Path}: {Message}",
            title, context.Request.Method, context.Request.Path, exception.Message);

        return new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = exception.Message,
            Type = type
        };
    }

    private ProblemDetails CreateUnexpectedProblem(HttpContext context, Exception exception)
    {
        _logger.LogError(exception, "Unhandled exception on {Method} {Path}",
            context.Request.Method, context.Request.Path);

        return new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred",
            // Outside Development the client only gets a generic message: no stack trace,
            // SQL text or other internal details.
            Detail = _environment.IsDevelopment()
                ? exception.ToString()
                : "Please try again later. If the problem continues, contact support and quote the trace id.",
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.6.1"
        };
    }
}
