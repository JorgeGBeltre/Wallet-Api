using System.Collections.Concurrent;
using StackExchange.Redis;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.Middleware;

/// <summary>
/// Provides idempotency for unsafe (POST) requests carrying an "Idempotency-Key"
/// header: the first response is cached and replayed on subsequent retries so the
/// underlying financial operation never executes twice across processes or replicas.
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

        var rawKey = keyValues.ToString().Trim();
        var userId = context.User?.FindFirst("sub")?.Value;
        var key = !string.IsNullOrEmpty(userId) ? $"{userId}:{rawKey}" : rawKey;
        var store = context.RequestServices.GetRequiredService<IIdempotencyStore>();
        var redis = context.RequestServices.GetService<IConnectionMultiplexer>();

        var sem = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        var acquiredLocal = await sem.WaitAsync(TimeSpan.FromSeconds(15), context.RequestAborted);
        if (!acquiredLocal)
        {
            await WriteConflictAsync(context, key);
            return;
        }

        string? redisLockToken = null;
        IDatabase? redisDb = null;
        string redisLockKey = $"idem_lock:{key}";

        try
        {
            if (redis is { IsConnected: true })
            {
                redisDb = redis.GetDatabase();
                redisLockToken = Guid.NewGuid().ToString("N");
                var acquiredRedis = await redisDb.StringSetAsync(
                    redisLockKey,
                    redisLockToken,
                    TimeSpan.FromSeconds(30),
                    When.NotExists);

                if (!acquiredRedis)
                {
                    // Another replica is currently executing this idempotency key; check if it just finished.
                    var alreadyCached = await store.TryGetAsync(key, context.RequestAborted);
                    if (alreadyCached is not null)
                    {
                        context.Response.StatusCode = alreadyCached.StatusCode;
                        context.Response.ContentType = alreadyCached.ContentType;
                        await context.Response.WriteAsync(alreadyCached.Body, context.RequestAborted);
                        return;
                    }

                    redisLockToken = null;
                    await WriteConflictAsync(context, key);
                    return;
                }
            }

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
            if (redisDb is not null && redisLockToken is not null)
            {
                try
                {
                    // Release lock only if we still own it
                    const string unlockScript = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";
                    await redisDb.ScriptEvaluateAsync(unlockScript, new RedisKey[] { redisLockKey }, new RedisValue[] { redisLockToken });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to release Redis idempotency lock for key {Key}", key);
                }
            }

            sem.Release();
            if (sem.CurrentCount > 0)
            {
                _locks.TryRemove(key, out _);
            }
        }
    }

    private async Task WriteConflictAsync(HttpContext context, string key)
    {
        _logger.LogWarning("Concurrent idempotency conflict on key {Key}", key);
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync("{\"error\":\"A request with this idempotency key is already in progress.\"}", context.RequestAborted);
    }
}
