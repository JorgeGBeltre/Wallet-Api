using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities;

/// <summary>
/// Represents a tokenized payment method (Card / NFC / Digital Wallet) stored for a customer.
/// Complies with PCI-DSS: Full PAN, PIN, CVV and raw track data are NEVER stored.
/// Only provider tokens, brand, masked digits and expiration are retained.
/// </summary>
public class PaymentMethod : AuditableEntity
{
    public PaymentMethod() : base(Guid.NewGuid()) { }

    public Guid UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public string PaymentToken { get; set; } = string.Empty;
    public string CardBrand { get; set; } = "UNKNOWN";
    public string Last4 { get; set; } = string.Empty;
    public string ExpirationMonth { get; set; } = string.Empty;
    public string ExpirationYear { get; set; } = string.Empty;
    public string CardholderName { get; set; } = string.Empty;
    public string Provider { get; set; } = "Stripe";
    public string? ProviderCustomerId { get; set; }
    public string? ProviderPaymentMethodId { get; set; }
    public bool IsDefault { get; set; } = false;
    public bool IsActive { get; set; } = true;
}
