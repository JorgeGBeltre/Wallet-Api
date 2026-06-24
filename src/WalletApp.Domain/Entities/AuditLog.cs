using System;

namespace WalletApp.Domain.Entities
{
    public class AuditLog
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? UserId { get; set; }
        public string Action { get; set; } = string.Empty; // e.g. LOGIN_SUCCESS, TRX_FIRMADA
        public string? ResourceType { get; set; }          // e.g. WALLET, TRANSACTION
        public string? ResourceId { get; set; }
        public string? IpAddress { get; set; }
        public string? UserAgent { get; set; }
        public string? Metadata { get; set; }               // JSON metadata
        public string Severity { get; set; } = "INFO";      // INFO, WARNING, CRITICAL
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
