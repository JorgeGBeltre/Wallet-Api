using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Events;

/// <summary>Raised when a new wallet is created for a user.</summary>
public sealed record WalletCreatedDomainEvent(
    Guid Id,
    DateTime OccurredOn,
    Guid WalletId,
    Guid UserId,
    string PublicAddress,
    string BlockchainNetwork) : IDomainEvent
{
    public static WalletCreatedDomainEvent Create(Guid walletId, Guid userId, string publicAddress, string network) =>
        new(Guid.NewGuid(), DateTime.UtcNow, walletId, userId, publicAddress, network);
}
