using System;

namespace WalletApp.Domain.Entities
{
    /// <summary>
    /// Stores the outcome of a processed request keyed by its client-supplied
    /// Idempotency-Key, so retries of the same financial operation return the
    /// original response instead of executing twice.
    /// </summary>
    public class IdempotencyRecord
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Key { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public int StatusCode { get; set; }
        public string ResponseBody { get; set; } = string.Empty;
        public string ContentType { get; set; } = "application/json";
        public DateTime CreatedAt { get; set; }
    }
}
