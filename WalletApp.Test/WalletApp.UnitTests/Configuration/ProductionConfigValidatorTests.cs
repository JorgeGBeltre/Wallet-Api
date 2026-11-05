using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using WalletApp.API.Configuration;

namespace WalletApp.UnitTests.Configuration;

public sealed class ProductionConfigValidatorTests
{
    /// <summary>
    /// Minimal <see cref="IHostEnvironment"/> stub so tests can drive
    /// <see cref="ProductionConfigValidator.Validate"/> without spinning up a host.
    /// </summary>
    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "WalletApp.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    /// <summary>
    /// A complete, otherwise-VALID Production configuration (every existing
    /// ProductionConfigValidator check satisfied) with all blockchain networks left
    /// on their default testnets, so tests can isolate the mainnet-RPC check.
    /// </summary>
    private static Dictionary<string, string?> ValidBaseline() => new()
    {
        ["Encryption:CardKey"] = "ThisIsARealNonDefaultKey1234567890!!",
        ["Security:LocalDevKek"] = "RealProductionMasterKek32BytesLong!!",
        ["Jwt:RsaPrivateKey"] = "-----BEGIN PRIVATE KEY-----\nMIIFake\n-----END PRIVATE KEY-----",
        ["Webhooks:MonCash:Secret"] = "real-moncash-secret-value",
        ["Webhooks:Kyc:Secret"] = "real-kyc-secret-value",
        ["PayPal:WebhookId"] = "WH-REAL-12345",
        ["Email:Host"] = "smtp.real-provider.com",
        ["ConnectionStrings:DefaultConnection"] = "Host=db;Database=walletapp;Username=app;Password=SomeRealSecret!",
        ["Blockchain:Solana:Network"] = "Devnet",
        ["Blockchain:Ethereum:Network"] = "Sepolia",
        ["Blockchain:Bitcoin:Network"] = "TestNet",
    };

    private static IConfiguration BuildConfig(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Validate_Passes_ForValidTestnetProductionConfig()
    {
        var config = BuildConfig(ValidBaseline());
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_Throws_WhenNeitherVaultUriNorLocalKekConfigured()
    {
        var values = ValidBaseline();
        values.Remove("Security:LocalDevKek");
        var config = BuildConfig(values);
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*AZURE_KEY_VAULT_URI*Security:LocalDevKek*");
    }

    [Fact]
    public void Validate_Passes_WhenOptionalProvidersDisabledExplicitly()
    {
        var values = ValidBaseline();
        values.Remove("Webhooks:MonCash:Secret");
        values["MonCash:Enabled"] = "false";
        values.Remove("Webhooks:Kyc:Secret");
        values["Kyc:Provider"] = "manual";
        values.Remove("PayPal:WebhookId");
        values["PayPal:Enabled"] = "false";

        var config = BuildConfig(values);
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_Throws_WhenMainnetChainHasEmptyRpc()
    {
        var values = ValidBaseline();
        values["Blockchain:Ethereum:Network"] = "Mainnet";
        values["Blockchain:Ethereum:RpcUrl"] = "";
        var config = BuildConfig(values);
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Blockchain:Ethereum:RpcUrl*");
    }

    [Fact]
    public void Validate_Throws_WhenMainnetChainHasPlaceholderRpc()
    {
        var values = ValidBaseline();
        values["Blockchain:Solana:Network"] = "Mainnet";
        values["Blockchain:Solana:RpcUrl"] = "https://api.mainnet-beta.solana.com/your-api-key";
        var config = BuildConfig(values);
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Blockchain:Solana:RpcUrl*");
    }

    [Fact]
    public void Validate_Passes_WhenMainnetChainHasRealRpc()
    {
        var values = ValidBaseline();
        values["Blockchain:Bitcoin:Network"] = "Mainnet";
        values["Blockchain:Bitcoin:RpcUrl"] = "https://real.example/api";
        var config = BuildConfig(values);
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_NoOp_WhenNotProduction()
    {
        var config = BuildConfig(new Dictionary<string, string?>());
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Development };

        var act = () => ProductionConfigValidator.Validate(config, env);

        act.Should().NotThrow();
    }
}
