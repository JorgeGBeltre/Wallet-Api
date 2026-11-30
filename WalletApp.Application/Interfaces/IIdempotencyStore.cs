namespace WalletApp.Application.Interfaces;

public sealed record IdempotentResponse(int StatusCode, string ContentType, string Body, string? Endpoint = null);

/// <summary>
/// Persists and retrieves cached responses keyed by a client Idempotency-Key,
/// so retried financial requests are not executed twice.
/// </summary>
public interface IIdempotencyStore
{
    Task<IdempotentResponse?> TryGetAsync(string key, CancellationToken ct = default);

    /// <summary>Stores the response. Returns false if the key was already taken (concurrent replay).</summary>
    Task<bool> TrySaveAsync(string key, string endpoint, int statusCode, string contentType, string body, CancellationToken ct = default);
}
