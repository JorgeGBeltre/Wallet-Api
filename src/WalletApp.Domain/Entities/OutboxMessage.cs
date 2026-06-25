using System;

namespace WalletApp.Domain.Entities
{
    /// <summary>
    /// Transactional Outbox row. Domain events are persisted here in the same
    /// transaction as the state change, then dispatched asynchronously by a
    /// background worker — guaranteeing at-least-once delivery.
    /// </summary>
    public class OutboxMessage
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Assembly-qualified type name used to rehydrate the event.</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>JSON-serialized event payload.</summary>
        public string Content { get; set; } = string.Empty;

        public DateTime OccurredOnUtc { get; set; }
        public DateTime? ProcessedOnUtc { get; set; }
        public string? Error { get; set; }
        public int RetryCount { get; set; }
    }
}
