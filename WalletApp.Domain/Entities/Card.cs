using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class Card : AuditableEntity
    {
        public Card() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;

        public string CardholderName { get; set; } = string.Empty;
        public string Last4Digits { get; set; } = string.Empty;
        public string EncryptedCardNumber { get; set; } = string.Empty; // AES-256 encrypted
        // PCI-DSS: CVV/CVC must never be persisted after authorization. A non-reversible
        // card token is stored instead and used to reference the card with the processor.
        public string CardToken { get; set; } = string.Empty;
        public string ExpirationMonth { get; set; } = string.Empty;
        public string ExpirationYear { get; set; } = string.Empty;
        public string CardType { get; set; } = "VISA";  // VISA, MASTERCARD, AMEX
        public string CardCategory { get; set; } = "DEBIT"; // DEBIT, CREDIT
        public string BillingAddress { get; set; } = string.Empty;
        public bool IsDefault { get; set; } = false;
        public bool IsActive { get; set; } = true;
    }
}
