using MediatR;

namespace WalletApp.Domain.Primitives;

/// <summary>
/// Marker interface for domain events. Extends INotification to be handled by MediatR.
/// </summary>
public interface IDomainEvent : INotification
{
    Guid Id { get; }
    DateTime OccurredOn { get; }
}
