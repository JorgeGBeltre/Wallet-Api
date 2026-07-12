using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;

namespace WalletApp.Application.Interfaces
{
    public interface IWalletService
    {
        Task<List<Wallet>> CreateHdWalletsForUserAsync(User user);
        Task<WalletBalanceResponse> GetBalancesAsync(Guid userId);
        Task<SendCryptoResponse> SendCryptoAsync(Guid userId, SendCryptoRequest request);
        Task<SwapResponse> SwapCryptoAsync(Guid userId, SwapRequest request);
        Task<PagedResult<TransactionDto>> GetTransactionHistoryAsync(Guid userId, int page, int pageSize);
    }
}
