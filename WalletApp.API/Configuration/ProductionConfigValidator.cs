namespace WalletApp.API.Configuration;

/// <summary>
/// Fails fast at startup when the application runs in Production with insecure
/// placeholder/default secrets still in place. This prevents accidentally shipping
/// development credentials to a live environment.
/// </summary>
public static class ProductionConfigValidator
{
    public static void Validate(IConfiguration config, IHostEnvironment env)
    {
        if (!env.IsProduction())
            return;

        var problems = new List<string>();

        var cardKey = config["Encryption:CardKey"];
        if (string.IsNullOrWhiteSpace(cardKey) ||
            cardKey == "WalletCardEncKey32Bytes!2025Prod" ||
            cardKey.Length < 32)
        {
            problems.Add("Encryption:CardKey must be set to a non-default value of at least 32 characters.");
        }

        // JWT signing key: in Production the RS256 private key MUST be injected
        // (env / Key Vault). Without it RsaKeyProvider falls back to generating an
        // ephemeral key and persisting it to disk — a different key per replica,
        // lost on restart, which silently invalidates every issued token.
        var rsaPrivateKey = config["Jwt:RsaPrivateKey"];
        if (string.IsNullOrWhiteSpace(rsaPrivateKey) ||
            !rsaPrivateKey.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            problems.Add("Jwt:RsaPrivateKey must be set to a PEM-encoded RSA private key (inject via env / Key Vault).");
        }

        foreach (var provider in new[] { "MonCash", "Kyc" })
        {
            var secret = config[$"Webhooks:{provider}:Secret"];
            if (string.IsNullOrWhiteSpace(secret) || secret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                problems.Add($"Webhooks:{provider}:Secret must be set to a real value (placeholder detected).");
        }

        // PayPal webhooks are verified via PayPal's certificate-based scheme (not a shared
        // secret), so a configured webhook id is required for the webhook to authenticate.
        if (string.IsNullOrWhiteSpace(config["PayPal:WebhookId"]))
            problems.Add("PayPal:WebhookId must be set (from the PayPal dashboard) to verify webhook signatures.");

        // Without a real SMTP host the app falls back to a log-only email sender, so OTP and
        // verification codes would never reach users — broken auth in production.
        if (string.IsNullOrWhiteSpace(config["Email:Host"]))
            problems.Add("Email:Host must be set so OTP and verification emails are actually delivered.");

        var connection = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection))
            problems.Add("ConnectionStrings:DefaultConnection is required.");
        else if (connection.Contains("walletapp123", StringComparison.OrdinalIgnoreCase))
            problems.Add("ConnectionStrings:DefaultConnection still uses the default development password.");

        var ethRpc = config["Blockchain:Ethereum:RpcUrl"];
        if (!string.IsNullOrWhiteSpace(ethRpc) && ethRpc.Contains("your-api-key", StringComparison.OrdinalIgnoreCase))
            problems.Add("Blockchain:Ethereum:RpcUrl still contains the placeholder API key.");

        // The app defaults every chain to testnet (SOL Devnet / ETH Sepolia / BTC Testnet).
        // Mainnet is opt-in via config; if a chain is switched to Mainnet its RPC endpoint
        // must be a real, non-placeholder value or the app would silently talk to nothing
        // (or a dev placeholder) while handling real funds.
        foreach (var chain in new[] { "Solana", "Ethereum", "Bitcoin" })
        {
            var network = config[$"Blockchain:{chain}:Network"];
            if (string.IsNullOrWhiteSpace(network) || !network.Equals("Mainnet", StringComparison.OrdinalIgnoreCase))
                continue;

            var rpcUrl = config[$"Blockchain:{chain}:RpcUrl"];
            if (string.IsNullOrWhiteSpace(rpcUrl) || rpcUrl.Contains("your-api-key", StringComparison.OrdinalIgnoreCase))
                problems.Add($"Blockchain:{chain}:RpcUrl must be a real endpoint when {chain} runs on Mainnet.");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "Invalid production configuration:" + Environment.NewLine +
                string.Join(Environment.NewLine, problems.Select(p => " - " + p)));
        }
    }
}
