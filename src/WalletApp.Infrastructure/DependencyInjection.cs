using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Blockchain;
using WalletApp.Infrastructure.Data;
using WalletApp.Infrastructure.Data.Repositories;
using WalletApp.Infrastructure.External.MonCash;
using WalletApp.Infrastructure.External.PayPal;
using WalletApp.Infrastructure.Security;
using WalletApp.Security.Services;

namespace WalletApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ─── Database ──────────────────────────────────────────────────────────
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                b => b.MigrationsAssembly("WalletApp.Infrastructure")));

        // Register AppDbContext also as IUnitOfWork (same scoped instance)
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());

        // ─── Repositories ──────────────────────────────────────────────────────
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<IOtpCodeRepository, OtpCodeRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IUserSessionRepository, UserSessionRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<ICardRepository, CardRepository>();

        // ─── Security Services ─────────────────────────────────────────────────
        services.AddSingleton<IEncryptionService, EncryptionService>();
        services.AddSingleton<IArgon2Service, Argon2Service>();
        services.AddScoped<IKeyVaultService, KeyVaultService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<ITokenService, TokenService>();

        // ─── Blockchain ────────────────────────────────────────────────────────
        services.AddScoped<ISolanaBlockchainService, SolanaBlockchainService>();

        // ─── External HTTP Clients ─────────────────────────────────────────────
        services.AddHttpClient<IPayPalService, PayPalService>();
        services.AddHttpClient<IMonCashClient, MonCashClient>();

        return services;
    }
}
