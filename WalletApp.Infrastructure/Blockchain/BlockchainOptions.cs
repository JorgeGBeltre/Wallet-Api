using System.Collections.Generic;

namespace WalletApp.Infrastructure.Blockchain;

/// <summary>
/// Strongly-typed blockchain configuration bound from the "Blockchain" section.
/// Centralizes the network (Devnet/Testnet/Mainnet) and RPC endpoint per chain so
/// the same code can target any environment.
/// </summary>
public sealed class BlockchainOptions
{
    public const string SectionName = "Blockchain";

    public ChainOptions Solana { get; set; } = new() { Network = "Devnet" };
    public ChainOptions Ethereum { get; set; } = new() { Network = "Sepolia" };
    public ChainOptions Bitcoin { get; set; } = new() { Network = "TestNet" };

    public IEnumerable<(string Chain, ChainOptions Options)> All()
    {
        yield return ("Solana", Solana);
        yield return ("Ethereum", Ethereum);
        yield return ("Bitcoin", Bitcoin);
    }
}

public sealed class ChainOptions
{
    /// <summary>Logical network name, e.g. Devnet, Testnet, Sepolia, Mainnet.</summary>
    public string Network { get; set; } = string.Empty;

    /// <summary>RPC/HTTP endpoint. Required for Mainnet.</summary>
    public string? RpcUrl { get; set; }

    /// <summary>ERC-20 USDC contract address (Ethereum).</summary>
    public string? UsdcContract { get; set; }

    /// <summary>SPL USDC token mint (Solana).</summary>
    public string? UsdcMint { get; set; }

    /// <summary>USDC decimal places. USDC uses 6 decimals on both Ethereum and Solana.</summary>
    public int UsdcDecimals { get; set; } = 6;

    public bool IsMainnet =>
        Network.Equals("Mainnet", System.StringComparison.OrdinalIgnoreCase) ||
        Network.Equals("MainNet", System.StringComparison.OrdinalIgnoreCase);
}
