using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Events;

/// <summary>Raised when a new user completes registration.</summary>
public sealed record UserRegisteredDomainEvent(
    Guid Id,
    DateTime OccurredOn,
    Guid UserId,
    string Email,
    string FullName) : IDomainEvent
{
    public static UserRegisteredDomainEvent Create(Guid userId, string email, string fullName) =>
        new(Guid.NewGuid(), DateTime.UtcNow, userId, email, fullName);
}
