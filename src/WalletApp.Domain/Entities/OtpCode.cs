using System;
using WalletApp.Domain.Enums;

namespace WalletApp.Domain.Entities
{
    public class OtpCode
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;
        public string CodeHash { get; set; } = string.Empty; // BCrypt hash of the 6-digit OTP
        public OtpPurpose Purpose { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? UsedAt { get; set; }
        public int Attempts { get; set; } = 0;
        public int MaxAttempts { get; set; } = 3;
        public string? IpAddress { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
