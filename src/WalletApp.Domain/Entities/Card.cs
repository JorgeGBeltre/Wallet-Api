using System;

namespace WalletApp.Domain.Entities
{
    public class Card
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;

        public string CardholderName { get; set; } = string.Empty;
        public string Last4Digits { get; set; } = string.Empty;
        public string EncryptedCardNumber { get; set; } = string.Empty; // AES-256 encrypted
        public string EncryptedCvv { get; set; } = string.Empty;        // AES-256 encrypted, never stored plain
        public string ExpirationMonth { get; set; } = string.Empty;
        public string ExpirationYear { get; set; } = string.Empty;
        public string CardType { get; set; } = "VISA";  // VISA, MASTERCARD, AMEX
        public string CardCategory { get; set; } = "DEBIT"; // DEBIT, CREDIT
        public string BillingAddress { get; set; } = string.Empty;
        public bool IsDefault { get; set; } = false;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
