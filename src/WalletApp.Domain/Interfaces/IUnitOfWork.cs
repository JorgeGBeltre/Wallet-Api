namespace WalletApp.Domain.Interfaces;

/// <summary>
/// Unit of Work pattern — all persistence changes go through here.
/// Repositories do NOT call SaveChanges directly.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
