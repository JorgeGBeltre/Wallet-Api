using System;
using System.Collections.Generic;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class User : AuditableEntity
    {
        public User() : base(Guid.NewGuid()) { }

        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public byte[] PasswordSalt { get; set; } = Array.Empty<byte>();
        public string? GoogleId { get; set; }
        public string KycStatus { get; set; } = "PENDING";
        public bool IsActive { get; set; } = false;
        public bool IsLocked { get; set; } = false;
        public int FailedLoginAttempts { get; set; } = 0;
        public DateTime? LockedUntil { get; set; }
        public DateTime? LastLoginAt { get; set; }
        public string? LastLoginIp { get; set; }
        public string? TotpSecret { get; set; }
        public bool TotpEnabled { get; set; } = false;

        // Navigation properties
        public virtual ICollection<Wallet> Wallets { get; set; } = new List<Wallet>();
        public virtual ICollection<UserSession> Sessions { get; set; } = new List<UserSession>();
        public virtual ICollection<OtpCode> OtpCodes { get; set; } = new List<OtpCode>();
        public virtual ICollection<Card> Cards { get; set; } = new List<Card>();
        public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    }
}
