using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using StackExchange.Redis;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Blockchain;
using WalletApp.Infrastructure.Data;
using WalletApp.Infrastructure.Data.Repositories;
using WalletApp.Infrastructure.External;
using WalletApp.Infrastructure.External.Kyc;
using WalletApp.Infrastructure.External.MonCash;
using WalletApp.Infrastructure.External.Notifications;
using WalletApp.Infrastructure.External.PayPal;
using WalletApp.Infrastructure.External.Prices;
using WalletApp.Infrastructure.External.Yields;
using WalletApp.Infrastructure.Caching;
using WalletApp.Infrastructure.External.Stripe;
using WalletApp.Infrastructure.Redis;
using WalletApp.Infrastructure.Security;
using WalletApp.Infrastructure.Security.Services;

namespace WalletApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ─── Blockchain Options & Validation ─────────────────────────────────
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        bool isProduction = string.Equals(env, "Production", StringComparison.OrdinalIgnoreCase);

        var blockchainSection = configuration.GetSection(BlockchainOptions.SectionName);
        var blockchainOpts = new BlockchainOptions();
        blockchainSection.Bind(blockchainOpts);

        foreach (var (chain, chainOpts) in blockchainOpts.All())
        {
            if (string.IsNullOrWhiteSpace(chainOpts.Network))
            {
                throw new InvalidOperationException($"Blockchain configuration error: Network is missing for {chain}.");
            }

            if (isProduction)
            {
                if (chainOpts.IsMainnet && (string.IsNullOrWhiteSpace(chainOpts.RpcUrl) || !Uri.TryCreate(chainOpts.RpcUrl, UriKind.Absolute, out _)))
                {
                    throw new InvalidOperationException($"Blockchain configuration error: A valid absolute RpcUrl is required for {chain} on Mainnet in production.");
                }
            }
        }

        services.Configure<BlockchainOptions>(blockchainSection);

        // ─── Database ──────────────────────────────────────────────────────────
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                b => b.MigrationsAssembly("WalletApp.Infrastructure")));

        // Register UnitOfWork (which uses ApplicationDbContext)
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // ─── RET registry (safetix rotating-token P2P transfers) ────────────────
        // Uses Redis for its native TTL + atomic GETDEL when configured; otherwise
        // falls back to a process-local store (single-instance dev only).
        var redisConnection = configuration.GetConnectionString("RedisConnection");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            var redisConfig = ConfigurationOptions.Parse(redisConnection);
            redisConfig.AbortOnConnectFail = false; // don't crash startup if Redis is briefly down
            services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(redisConfig));
            services.AddScoped<IRetRegistry, RedisRetRegistry>();
            services.AddSingleton<ITokenBlacklist, RedisTokenBlacklist>();
            services.AddSingleton<ICacheService, RedisCacheService>();
        }
        else
        {
            services.AddSingleton<IRetRegistry, InMemoryRetRegistry>();
            services.AddSingleton<ITokenBlacklist, InMemoryTokenBlacklist>();
            services.AddSingleton<ICacheService, InMemoryCacheService>();
        }

        // Transactional Outbox dispatcher
        services.AddHostedService<OutboxProcessor>();

        // Transaction confirmation dispatcher
        services.AddHostedService<TransactionConfirmationProcessor>();

        // ─── Signup & Onboarding Options ──────────────────────────────────────
        services.Configure<WalletApp.Application.Common.Options.SignupOptions>(
            configuration.GetSection(WalletApp.Application.Common.Options.SignupOptions.SectionName));

        // ─── Repositories ──────────────────────────────────────────────────────
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<IOtpCodeRepository, OtpCodeRepository>();
        services.AddScoped<ISignupSessionRepository, SignupSessionRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IUserSessionRepository, UserSessionRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<ICardRepository, CardRepository>();
        services.AddScoped<IPaymentMethodRepository, PaymentMethodRepository>();
        services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
        services.AddScoped<ILedgerRepository, LedgerRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IPaymentProvider, StripePaymentProvider>();
        services.AddScoped<ITokenizationService, PaymentTokenizationService>();

        // ─── Security Services ─────────────────────────────────────────────────
        services.AddSingleton<IEncryptionService, EncryptionService>();
        services.AddSingleton<IArgon2Service, Argon2Service>();
        services.AddSingleton<IRsaKeyProvider, RsaKeyProvider>();
        services.AddSingleton<IWebhookSignatureValidator, WebhookSignatureValidator>();
        services.AddScoped<IKeyVaultService, KeyVaultService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<IAccountActivationService, AccountActivationService>();
        services.AddSingleton<ITotpService, TotpService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IGoogleTokenValidator, GoogleTokenValidator>();

        // In-memory cache used for JWKS (Firebase) and PayPal OAuth token reuse
        services.AddMemoryCache();
        services.AddHttpClient<IFirebasePhoneTokenValidator, FirebasePhoneTokenValidator>()
            .AddStandardResilienceHandler();

        // ─── Notifications (OTP delivery) ──────────────────────────────────────
        // Real SMTP email when configured (MailKit); otherwise log-only for development.
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        if (!string.IsNullOrWhiteSpace(configuration[$"{EmailOptions.SectionName}:Host"]))
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, LoggingEmailSender>();

        var smsSection = configuration.GetSection(SmsOptions.SectionName);
        services.Configure<SmsOptions>(smsSection);
        var smsOpts = new SmsOptions();
        smsSection.Bind(smsOpts);
        if (smsOpts.IsTwilioConfigured)
        {
            services.AddHttpClient<ISmsSender, TwilioSmsSender>()
                .AddStandardResilienceHandler();
        }
        else
        {
            services.AddSingleton<ISmsSender, LoggingSmsSender>();
        }

        services.AddScoped<IOtpNotificationService, OtpNotificationService>();

        // ─── Blockchain ────────────────────────────────────────────────────────
        services.AddScoped<ISolanaBlockchainService, SolanaBlockchainService>();
        services.AddScoped<IEthereumBlockchainService, EthereumBlockchainService>();
        // Bitcoin queries a block explorer over HTTP — apply RPC resilience.
        services.AddHttpClient<IBitcoinBlockchainService, BitcoinBlockchainService>()
            .AddStandardResilienceHandler();

        // ─── Price oracle (USD spot prices via CoinGeckos free API) ────────────
        services.AddHttpClient<IPriceOracle, CoinGeckoPriceOracle>(client =>
            {
                client.BaseAddress = new Uri("https://api.coingecko.com/api/v3/");
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .AddStandardResilienceHandler();

        // ─── DeFi yield feed (curated pool APYs via DeFiLlama's free API) ──────
        services.AddHttpClient<IYieldFeed, DeFiLlamaYieldFeed>(client =>
            {
                client.BaseAddress = new Uri("https://yields.llama.fi/");
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .AddStandardResilienceHandler();

        // ─── External HTTP Clients (retry + circuit breaker + timeout) ─────────
        services.AddHttpClient<IPayPalService, PayPalService>()
            .AddStandardResilienceHandler();
        services.AddHttpClient<IMonCashClient, MonCashClient>()
            .AddStandardResilienceHandler();

        // ─── KYC provider (Sumsub) ──────────────────────────────────────────────
        // Config-gated: empty Kyc:ApiToken/SecretKey keeps IsConfigured=false, so
        // KycService returns the honest Kyc.NotConfigured failure without ever calling out.
        services.Configure<KycOptions>(configuration.GetSection(KycOptions.SectionName));
        services.AddHttpClient<IKycProviderClient, SumsubKycProviderClient>()
            .AddStandardResilienceHandler();

        // ─── Stripe Payment Integration ─────────────────────────────────────────
        services.AddScoped<IStripeService, StripeService>();

        // ─── Swapped.com On-Ramp & Off-Ramp Integration ─────────────────────────
        services.AddHttpClient<ISwappedService, WalletApp.Infrastructure.External.Swapped.SwappedService>()
            .AddStandardResilienceHandler();

        return services;
    }
}
