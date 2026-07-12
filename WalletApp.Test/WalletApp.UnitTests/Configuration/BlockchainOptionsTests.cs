using Microsoft.Extensions.Configuration;
using WalletApp.Infrastructure.Blockchain;

namespace WalletApp.UnitTests.Configuration;

public sealed class BlockchainOptionsTests
{
    private static BlockchainOptions Bind(Dictionary<string, string?> values)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        return config.GetSection(BlockchainOptions.SectionName).Get<BlockchainOptions>()!;
    }

    [Fact]
    public void BindsUsdcTokenConfig_ForSolanaAndEthereum_Devnet()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Blockchain:Solana:Network"] = "Devnet",
            ["Blockchain:Solana:UsdcMint"] = "4zMMC9srt5Ri5X14GAgXhaHii3GnPAEERYPJgZJDncDU",
            ["Blockchain:Solana:UsdcDecimals"] = "6",
            ["Blockchain:Ethereum:Network"] = "Sepolia",
            ["Blockchain:Ethereum:UsdcContract"] = "0x1c7D4B196Cb0C7B01d743Fbc6116a902379C7238",
        });

        options.Solana.UsdcMint.Should().Be("4zMMC9srt5Ri5X14GAgXhaHii3GnPAEERYPJgZJDncDU");
        options.Solana.UsdcDecimals.Should().Be(6);
        options.Ethereum.UsdcContract.Should().Be("0x1c7D4B196Cb0C7B01d743Fbc6116a902379C7238");
        options.Ethereum.IsMainnet.Should().BeFalse();
    }

    [Fact]
    public void IsMainnet_TrueWhenNetworkIsMainnet()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Blockchain:Ethereum:Network"] = "Mainnet",
        });

        options.Ethereum.IsMainnet.Should().BeTrue();
    }
}
