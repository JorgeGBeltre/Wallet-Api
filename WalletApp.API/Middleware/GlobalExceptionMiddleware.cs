using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Text.Json;

namespace WalletApp.API.Middleware;

/// <summary>
/// Global exception middleware — converts unhandled exceptions into
/// RFC 9457-compliant ProblemDetails responses.
/// </summary>
public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        if (context.Response.HasStarted)
            return;

        var (statusCode, title) = exception switch
        {
            KeyNotFoundException => (HttpStatusCode.NotFound, "Resource not found."),
            UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "Unauthorized."),
            ArgumentException or InvalidOperationException => (HttpStatusCode.BadRequest, "Bad request."),
            _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred.")
        };

        var message = !_env.IsDevelopment()
            ? (statusCode == HttpStatusCode.InternalServerError
                ? "An unexpected error occurred. Please try again later."
                : title)
            : exception.Message;

        var envelope = new WalletApp.API.Filters.ApiResponseEnvelope<object>(
            false,
            message,
            null,
            new List<string> { title }
        );

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)statusCode;

        var json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        await context.Response.WriteAsync(json);
    }
}
