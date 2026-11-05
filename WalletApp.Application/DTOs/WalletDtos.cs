using System;
using System.Collections.Generic;

namespace WalletApp.Application.DTOs
{
    public record WalletDto(
        Guid Id,
        string WalletName,
        string PublicAddress,
        string BlockchainNetwork,
        bool IsPrimary,
        string DerivationPath);

    public record AssetBalance(string Symbol, string Name, decimal Balance, decimal UsdValue, string PublicAddress);

    public record PriceDto(string Symbol, decimal UsdPrice);

    public record WalletBalanceResponse(
        decimal TotalUsdValue,
        List<AssetBalance> Assets);

    public record SendCryptoRequest(
        string BlockchainNetwork,
        string ToAddress,
        decimal Amount,
        string OtpCode,
        string? TokenSymbol = null);

    public record SendCryptoResponse(
        bool Success,
        string? TransactionHash,
        string? ErrorMessage);

    public record RegisterRetRequest(string Ret);

    public record ResolveRetRequest(string Ret, string BlockchainNetwork);

    public record ResolveRetResponse(
        string ToAddress,
        string BlockchainNetwork,
        string RecipientName);

    public record SwapRequest(
        string FromSymbol,
        string ToSymbol,
        decimal Amount);

    public record SwapResponse(
        bool Success,
        string? TransactionHash,
        string? ErrorMessage);

    public record ExportMnemonicRequest(string Password, string Code);

    public record MnemonicResponse(string Mnemonic);

    public record TransactionDto(
        Guid Id,
        string BlockchainNetwork,
        string FromAddress,
        string ToAddress,
        decimal Amount,
        decimal? Fee,
        string? TxHash,
        string Status,
        DateTime CreatedAt,
        DateTime? ConfirmedAt,
        bool IsIncoming);
}
