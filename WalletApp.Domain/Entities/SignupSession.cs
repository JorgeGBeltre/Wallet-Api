using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class SignupSession : AuditableEntity
    {
        public SignupSession() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;
        public string SessionToken { get; set; } = string.Empty;
        public string Step { get; set; } = "EMAIL_VERIFICATION"; // EMAIL_VERIFICATION, PHONE_VERIFICATION, TERMS_ACCEPTANCE, COMPLETED
        public DateTime ExpiresAt { get; set; }
        public string? IpAddress { get; set; }
        public bool IsCompleted { get; set; } = false;
    }
}
