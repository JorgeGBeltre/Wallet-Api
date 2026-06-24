using WalletApp.Shared;

namespace WalletApp.Domain.ValueObjects;

/// <summary>
/// Email value object — validates format and normalises to lowercase.
/// </summary>
public sealed class Email : IEquatable<Email>
{
    public string Value { get; }

    private Email(string value)
    {
        Value = value;
    }

    public static Result<Email> Create(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return DomainErrors.Email.Empty;

        email = email.Trim().ToLowerInvariant();

        if (email.Length > 254)
            return DomainErrors.Email.TooLong;

        if (!email.Contains('@') || !email.Contains('.'))
            return DomainErrors.Email.InvalidFormat;

        return new Email(email);
    }

    public bool Equals(Email? other) => other is not null && Value == other.Value;
    public override bool Equals(object? obj) => obj is Email email && Equals(email);
    public override int GetHashCode() => Value.GetHashCode(StringComparison.OrdinalIgnoreCase);
    public override string ToString() => Value;

    public static implicit operator string(Email email) => email.Value;
}

/// <summary>
/// Money value object — holds an amount and currency code.
/// </summary>
public sealed class Money : IEquatable<Money>
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Result<Money> Create(decimal amount, string currency)
    {
        if (amount < 0)
            return DomainErrors.Money.NegativeAmount;

        if (string.IsNullOrWhiteSpace(currency))
            return DomainErrors.Money.EmptyCurrency;

        return new Money(amount, currency.ToUpperInvariant());
    }

    public Money Add(Money other)
    {
        if (Currency != other.Currency)
            throw new InvalidOperationException("Cannot add money of different currencies.");
        return new Money(Amount + other.Amount, Currency);
    }

    public bool Equals(Money? other) =>
        other is not null && Amount == other.Amount && Currency == other.Currency;
    public override bool Equals(object? obj) => obj is Money money && Equals(money);
    public override int GetHashCode() => HashCode.Combine(Amount, Currency);
    public override string ToString() => $"{Amount:F8} {Currency}";
}

/// <summary>
/// PhoneNumber value object — validates basic international format.
/// </summary>
public sealed class PhoneNumber : IEquatable<PhoneNumber>
{
    public string Value { get; }

    private PhoneNumber(string value)
    {
        Value = value;
    }

    public static Result<PhoneNumber> Create(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return DomainErrors.PhoneNumber.Empty;

        phone = phone.Trim();

        if (!phone.StartsWith('+') || phone.Length < 7 || phone.Length > 16)
            return DomainErrors.PhoneNumber.InvalidFormat;

        return new PhoneNumber(phone);
    }

    public bool Equals(PhoneNumber? other) => other is not null && Value == other.Value;
    public override bool Equals(object? obj) => obj is PhoneNumber p && Equals(p);
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value;

    public static implicit operator string(PhoneNumber phone) => phone.Value;
}

/// <summary>
/// Domain-level error codes for value objects.
/// </summary>
public static class DomainErrors
{
    public static class Email
    {
        public static readonly Error Empty = new("Email.Empty", "Email address is required.");
        public static readonly Error TooLong = new("Email.TooLong", "Email address exceeds maximum length.");
        public static readonly Error InvalidFormat = new("Email.InvalidFormat", "Email address format is invalid.");
    }

    public static class Money
    {
        public static readonly Error NegativeAmount = new("Money.NegativeAmount", "Amount cannot be negative.");
        public static readonly Error EmptyCurrency = new("Money.EmptyCurrency", "Currency code is required.");
    }

    public static class PhoneNumber
    {
        public static readonly Error Empty = new("PhoneNumber.Empty", "Phone number is required.");
        public static readonly Error InvalidFormat = new("PhoneNumber.InvalidFormat", "Phone number must start with '+' and be 7–16 digits.");
    }
}
