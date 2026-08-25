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

        // Verification and Onboarding State
        public string AccountStatus { get; set; } = "PENDING_VERIFICATION"; // PENDING_VERIFICATION, ACTIVE, SUSPENDED, LOCKED, DISABLED
        
        public bool EmailVerified { get; set; } = false;
        public DateTime? EmailVerifiedAt { get; set; }
        public string? EmailVerificationMethod { get; set; } // "OTP", "GOOGLE"

        public bool PhoneVerified { get; set; } = false;
        public DateTime? PhoneVerifiedAt { get; set; }

        public string? GoogleSubject { get; set; }
        public bool GoogleVerified { get; set; } = false;
        public DateTime? GoogleVerifiedAt { get; set; }

        public bool TermsAccepted { get; set; } = false;
        public DateTime? TermsAcceptedAt { get; set; }
        public string? TermsVersion { get; set; }

        public bool PrivacyPolicyAccepted { get; set; } = false;
        public DateTime? PrivacyPolicyAcceptedAt { get; set; }
        public string? PrivacyPolicyVersion { get; set; }

        public bool WalletActivated { get; set; } = false;
        public DateTime? WalletActivatedAt { get; set; }

        // Encrypted BIP39 recovery mnemonic for this user's HD wallets. Never stored in
        // plaintext. Null for accounts created before this field existed (or if
        // encryption failed at creation time) — export must fail closed in that case.
        public string? EncryptedMnemonic { get; set; }

        // Navigation properties
        public virtual ICollection<Wallet> Wallets { get; set; } = new List<Wallet>();
        public virtual ICollection<UserSession> Sessions { get; set; } = new List<UserSession>();
        public virtual ICollection<OtpCode> OtpCodes { get; set; } = new List<OtpCode>();
        public virtual ICollection<SignupSession> SignupSessions { get; set; } = new List<SignupSession>();
        public virtual ICollection<Card> Cards { get; set; } = new List<Card>();
        public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    }
}
