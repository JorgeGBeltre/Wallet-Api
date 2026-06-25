using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Blockchain;
using WalletApp.Infrastructure.Data;
using WalletApp.Infrastructure.Data.Repositories;
using WalletApp.Infrastructure.External.MonCash;
using WalletApp.Infrastructure.External.Notifications;
using WalletApp.Infrastructure.External.PayPal;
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

        // Transactional Outbox dispatcher
        services.AddHostedService<OutboxProcessor>();

        // Transaction confirmation dispatcher
        services.AddHostedService<TransactionConfirmationProcessor>();

        // ─── Repositories ──────────────────────────────────────────────────────
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<IOtpCodeRepository, OtpCodeRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IUserSessionRepository, UserSessionRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<ICardRepository, CardRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();

        // ─── Security Services ─────────────────────────────────────────────────
        services.AddSingleton<IEncryptionService, EncryptionService>();
        services.AddSingleton<IArgon2Service, Argon2Service>();
        services.AddSingleton<IRsaKeyProvider, RsaKeyProvider>();
        services.AddSingleton<IWebhookSignatureValidator, WebhookSignatureValidator>();
        services.AddScoped<IKeyVaultService, KeyVaultService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<ITokenService, TokenService>();

        // ─── Notifications (OTP delivery) ──────────────────────────────────────
        services.AddSingleton<IEmailSender, LoggingEmailSender>();
        services.AddSingleton<ISmsSender, LoggingSmsSender>();
        services.AddScoped<IOtpNotificationService, OtpNotificationService>();

        // ─── Blockchain ────────────────────────────────────────────────────────
        services.AddScoped<ISolanaBlockchainService, SolanaBlockchainService>();
        services.AddScoped<IEthereumBlockchainService, EthereumBlockchainService>();
        // Bitcoin queries a block explorer over HTTP — apply RPC resilience.
        services.AddHttpClient<IBitcoinBlockchainService, BitcoinBlockchainService>()
            .AddStandardResilienceHandler();

        // ─── External HTTP Clients (retry + circuit breaker + timeout) ─────────
        services.AddHttpClient<IPayPalService, PayPalService>()
            .AddStandardResilienceHandler();
        services.AddHttpClient<IMonCashClient, MonCashClient>()
            .AddStandardResilienceHandler();

        return services;
    }
}
