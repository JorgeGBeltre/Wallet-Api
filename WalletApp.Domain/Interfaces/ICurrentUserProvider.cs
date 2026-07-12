namespace WalletApp.Domain.Interfaces;

/// <summary>
/// Provides access to the current authenticated user's ID/Username.
/// </summary>
public interface ICurrentUserProvider
{
    string? UserId { get; }
}
