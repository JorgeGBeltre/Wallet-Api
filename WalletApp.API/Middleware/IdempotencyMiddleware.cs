using System.Collections.Concurrent;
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
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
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

        var sem = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        var acquired = await sem.WaitAsync(TimeSpan.FromSeconds(15), context.RequestAborted);
        if (!acquired)
        {
            _logger.LogWarning("Timeout waiting for idempotency lock on key {Key}", key);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"error\":\"A request with this idempotency key is already in progress.\"}", context.RequestAborted);
            return;
        }

        try
        {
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
        finally
        {
            sem.Release();
            if (sem.CurrentCount > 0)
            {
                _locks.TryRemove(key, out _);
            }
        }
    }
}
