using WalletApp.Application.Interfaces;

namespace WalletApp.API.Middleware;

/// <summary>
/// Provides idempotency for unsafe (POST) requests carrying an "Idempotency-Key"
/// header: the first response is cached and replayed on subsequent retries so the
/// underlying financial operation never executes twice.
/// </summary>
public sealed class IdempotencyMiddleware
{
    private const string HeaderName = "Idempotency-Key";
    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) ||
            !context.Request.Headers.TryGetValue(HeaderName, out var keyValues) ||
            string.IsNullOrWhiteSpace(keyValues))
        {
            await _next(context);
            return;
        }

        var rawKey = keyValues.ToString();
        var userId = context.User?.FindFirst("sub")?.Value;
        var key = !string.IsNullOrEmpty(userId) ? $"{userId}:{rawKey}" : rawKey;
        var store = context.RequestServices.GetRequiredService<IIdempotencyStore>();

        // Replay a previously cached response, if any.
        var cached = await store.TryGetAsync(key, context.RequestAborted);
        if (cached is not null)
        {
            _logger.LogInformation("Replaying idempotent response for key {Key}", key);
            context.Response.StatusCode = cached.StatusCode;
            context.Response.ContentType = cached.ContentType;
            await context.Response.WriteAsync(cached.Body, context.RequestAborted);
            return;
        }

        // Capture the response so it can be persisted for future replays.
        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await _next(context);
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        buffer.Position = 0;
        var bodyText = await new StreamReader(buffer).ReadToEndAsync();

        // Only cache deterministic outcomes; never cache server errors (allow retry).
        if (context.Response.StatusCode < 500)
        {
            var saved = await store.TrySaveAsync(
                key,
                $"{context.Request.Method} {context.Request.Path}",
                context.Response.StatusCode,
                context.Response.ContentType ?? "application/json",
                bodyText,
                context.RequestAborted);

            if (!saved)
                _logger.LogWarning("Concurrent request already stored idempotency key {Key}", key);
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody, context.RequestAborted);
    }
}
