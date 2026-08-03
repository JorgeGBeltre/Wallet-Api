using System;
using System.Threading.Tasks;
using WalletApp.Shared;

namespace WalletApp.Application.Interfaces;

public interface IAmlService
{
    Task<Result> ValidateTransactionAsync(Guid userId, decimal amount, string? blockchainNetwork = null);
}
