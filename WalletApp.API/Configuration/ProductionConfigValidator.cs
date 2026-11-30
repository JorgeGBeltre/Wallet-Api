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

        // Key-Encryption-Key (KEK) for HD wallet mnemonics and private keys:
        // Require either Azure Key Vault HSM or an explicit >=32-byte Security:LocalDevKek.
        var vaultUri = config["AZURE_KEY_VAULT_URI"];
        var localKek = config["Security:LocalDevKek"];
        if (string.IsNullOrWhiteSpace(vaultUri))
        {
            if (string.IsNullOrWhiteSpace(localKek) ||
                localKek == "LocalDeveloperMasterKeySeed2025!!" ||
                localKek.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
                System.Text.Encoding.UTF8.GetByteCount(localKek) < 32)
            {
                problems.Add("Either AZURE_KEY_VAULT_URI or a non-default Security:LocalDevKek (>= 32 bytes) must be configured.");
            }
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

        // MonCash webhook secret is required unless MonCash:Enabled is explicitly false.
        var monCashEnabled = !string.Equals(config["MonCash:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
        if (monCashEnabled)
        {
            var secret = config["Webhooks:MonCash:Secret"];
            if (string.IsNullOrWhiteSpace(secret) || secret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                problems.Add("Webhooks:MonCash:Secret must be set to a real value (or set MonCash:Enabled=false).");
        }

        // KYC webhook secret is required unless Kyc:Provider is explicitly set to 'manual'.
        var kycProvider = config["Kyc:Provider"];
        if (!string.Equals(kycProvider, "manual", StringComparison.OrdinalIgnoreCase))
        {
            var secret = config["Webhooks:Kyc:Secret"];
            if (string.IsNullOrWhiteSpace(secret) || secret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                problems.Add("Webhooks:Kyc:Secret must be set to a real value (or set Kyc:Provider=manual).");
        }

        // PayPal webhooks are verified via PayPal's certificate-based scheme (not a shared
        // secret), so a configured webhook id is required unless PayPal:Enabled is explicitly false.
        var payPalEnabled = !string.Equals(config["PayPal:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
        if (payPalEnabled && string.IsNullOrWhiteSpace(config["PayPal:WebhookId"]))
            problems.Add("PayPal:WebhookId must be set (from the PayPal dashboard) to verify webhook signatures (or set PayPal:Enabled=false).");

        // Stripe secret & webhook secret when Stripe:Enabled is explicitly true.
        if (string.Equals(config["Stripe:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
        {
            var stripeKey = config["Stripe:SecretKey"];
            if (string.IsNullOrWhiteSpace(stripeKey) || stripeKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                problems.Add("Stripe:SecretKey must be set when Stripe:Enabled=true.");

            var stripeWebhook = config["Stripe:WebhookSecret"];
            if (string.IsNullOrWhiteSpace(stripeWebhook) || stripeWebhook.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                problems.Add("Stripe:WebhookSecret must be set when Stripe:Enabled=true.");
        }

        // Swapped.com API & webhook secret when Swapped:Enabled is explicitly true.
        if (string.Equals(config["Swapped:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
        {
            var swappedKey = config["Swapped:ApiKey"];
            if (string.IsNullOrWhiteSpace(swappedKey) ||
                swappedKey.Contains("your_", StringComparison.OrdinalIgnoreCase) ||
                swappedKey.Contains("default", StringComparison.OrdinalIgnoreCase) ||
                swappedKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("Swapped:ApiKey must be set to a real value when Swapped:Enabled=true.");
            }

            var swappedSecret = !string.IsNullOrWhiteSpace(config["Swapped:WebhookSecret"])
                ? config["Swapped:WebhookSecret"]
                : config["Swapped:SecretKey"];
            if (string.IsNullOrWhiteSpace(swappedSecret) ||
                swappedSecret.Contains("your_", StringComparison.OrdinalIgnoreCase) ||
                swappedSecret.Contains("default", StringComparison.OrdinalIgnoreCase) ||
                swappedSecret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("Swapped:SecretKey (or Swapped:WebhookSecret) must be set to a real value when Swapped:Enabled=true.");
            }
        }

        // Swapped.com API & webhook secret when Swapped:Enabled is explicitly true.
        if (string.Equals(config["Swapped:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
        {
            var swappedKey = config["Swapped:ApiKey"];
            if (string.IsNullOrWhiteSpace(swappedKey) ||
                swappedKey.Contains("your_", StringComparison.OrdinalIgnoreCase) ||
                swappedKey.Contains("default", StringComparison.OrdinalIgnoreCase) ||
                swappedKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("Swapped:ApiKey must be set to a real value when Swapped:Enabled=true.");
            }

            var swappedSecret = !string.IsNullOrWhiteSpace(config["Swapped:WebhookSecret"])
                ? config["Swapped:WebhookSecret"]
                : config["Swapped:SecretKey"];
            if (string.IsNullOrWhiteSpace(swappedSecret) ||
                swappedSecret.Contains("your_", StringComparison.OrdinalIgnoreCase) ||
                swappedSecret.Contains("default", StringComparison.OrdinalIgnoreCase) ||
                swappedSecret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("Swapped:SecretKey (or Swapped:WebhookSecret) must be set to a real value when Swapped:Enabled=true.");
            }
        }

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
