using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Events;

/// <summary>Raised when a blockchain transaction is completed.</summary>
public sealed record TransactionCompletedDomainEvent(
    Guid Id,
    DateTime OccurredOn,
    Guid TransactionId,
    Guid UserId,
    decimal Amount,
    string BlockchainNetwork,
    string? TxHash) : IDomainEvent
{
    public static TransactionCompletedDomainEvent Create(
        Guid transactionId, Guid userId, decimal amount, string network, string? txHash) =>
        new(Guid.NewGuid(), DateTime.UtcNow, transactionId, userId, amount, network, txHash);
}
