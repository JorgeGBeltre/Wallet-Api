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

    private sealed class RefCountedLock
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int RefCount;
    }

    private static readonly object _locksSync = new();
    private static readonly Dictionary<string, RefCountedLock> _locks = new(StringComparer.Ordinal);
    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    private static RefCountedLock RentLock(string key)
    {
        lock (_locksSync)
        {
            if (!_locks.TryGetValue(key, out var entry))
            {
                entry = new RefCountedLock();
                _locks[key] = entry;
            }
            entry.RefCount++;
            return entry;
        }
    }

    private static void ReturnLock(string key, RefCountedLock entry)
    {
        lock (_locksSync)
        {
            entry.RefCount--;
            if (entry.RefCount <= 0)
            {
                _locks.Remove(key);
            }
        }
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

        var path = context.Request.Path.Value ?? string.Empty;
        var userId = context.User?.FindFirst("sub")?.Value;

        // Security: never apply idempotency caching to anonymous auth, webhooks, or secret-reveal endpoints (mnemonic/2FA).
        if (string.IsNullOrEmpty(userId) ||
            path.StartsWith("/api/v1/auth", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/webhook", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/mnemonic/export", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/2fa/", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var rawKey = keyValues.ToString().Trim();
        if (rawKey.Length > 128 || rawKey.Contains('\0'))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                "{\"success\":false,\"message\":\"Idempotency-Key must be between 1 and 128 valid characters.\"}",
                context.RequestAborted);
            return;
        }

        var key = $"{userId}:{rawKey}";
        var requestFingerprint = await BuildEndpointFingerprintAsync(context);
        var store = context.RequestServices.GetRequiredService<IIdempotencyStore>();
        var redis = context.RequestServices.GetService<IConnectionMultiplexer>();

        var lockEntry = RentLock(key);
        bool acquiredLocal = false;
        try
        {
            acquiredLocal = await lockEntry.Semaphore.WaitAsync(TimeSpan.FromSeconds(15), context.RequestAborted);
        }
        catch
        {
            ReturnLock(key, lockEntry);
            throw;
        }

        if (!acquiredLocal)
        {
            ReturnLock(key, lockEntry);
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
                        if (!IsCompatibleEndpoint(alreadyCached.Endpoint, requestFingerprint))
                        {
                            await WriteUnprocessableMismatchAsync(context);
                            return;
                        }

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
                if (!IsCompatibleEndpoint(cached.Endpoint, requestFingerprint))
                {
                    await WriteUnprocessableMismatchAsync(context);
                    return;
                }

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

            // Only cache deterministic 2xx successes; never cache 4xx/5xx errors so corrected retries are not poisoned.
            if (context.Response.StatusCode >= 200 && context.Response.StatusCode < 300)
            {
                var saved = await store.TrySaveAsync(
                    key,
                    requestFingerprint,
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

            lockEntry.Semaphore.Release();
            ReturnLock(key, lockEntry);
        }
    }

    private static async Task<string> BuildEndpointFingerprintAsync(HttpContext context)
    {
        context.Request.EnableBuffering();
        string bodyHash = string.Empty;
        if (context.Request.Body.CanSeek)
        {
            context.Request.Body.Position = 0;
            var hashBytes = await System.Security.Cryptography.SHA256.HashDataAsync(context.Request.Body, context.RequestAborted);
            context.Request.Body.Position = 0;
            bodyHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
        return $"{context.Request.Method} {context.Request.Path}#{bodyHash}";
    }

    private static bool IsCompatibleEndpoint(string? storedEndpoint, string currentFingerprint)
    {
        if (string.IsNullOrWhiteSpace(storedEndpoint))
            return true;

        // Legacy rows without '#bodyHash' match prefix; new rows match full method+path+bodyHash
        if (!storedEndpoint.Contains('#'))
        {
            var currentPrefix = currentFingerprint.Split('#')[0];
            return string.Equals(storedEndpoint, currentPrefix, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(storedEndpoint, currentFingerprint, StringComparison.Ordinal);
    }

    private static async Task WriteUnprocessableMismatchAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(
            "{\"success\":false,\"message\":\"Idempotency-Key cannot be reused with a different endpoint or request payload.\"}",
            context.RequestAborted);
    }

    private async Task WriteConflictAsync(HttpContext context, string key)
    {
        _logger.LogWarning("Concurrent idempotency conflict on key {Key}", key);
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync("{\"error\":\"A request with this idempotency key is already in progress.\"}", context.RequestAborted);
    }
}
