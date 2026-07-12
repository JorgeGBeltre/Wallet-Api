using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class UserSession : AuditableEntity
    {
        public UserSession() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;
        public string RefreshTokenHash { get; set; } = string.Empty;
        public string? DeviceId { get; set; }
        public string? DeviceName { get; set; }
        public string? IpAddress { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime ExpiresAt { get; set; }
        public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    }
}
