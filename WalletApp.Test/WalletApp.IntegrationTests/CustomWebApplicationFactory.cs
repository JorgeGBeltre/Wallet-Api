using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using WalletApp.Application.Interfaces;
using WalletApp.Infrastructure.Caching;
using WalletApp.Infrastructure.Data;
using WalletApp.Infrastructure.Redis;
using Xunit;

namespace WalletApp.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _dbContainer = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("walletapp")
        .WithUsername("walletapp")
        .WithPassword("walletapp123")
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Disable rate limiting for tests: the suite fires many auth requests from one loopback IP
        // and would otherwise trip the per-IP limiter, failing unrelated assertions with 429.
        builder.UseSetting("RateLimiting:Enabled", "false");

        builder.ConfigureServices(services =>
        {
            // Remove the existing DbContextOptions registration
            var dbContextDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));

            if (dbContextDescriptor != null)
            {
                services.Remove(dbContextDescriptor);
            }

            // Register DbContext with the container's connection string
            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseNpgsql(_dbContainer.GetConnectionString(),
                    b => b.MigrationsAssembly("WalletApp.Infrastructure"));
                options.ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
            });

            // Integration tests run with no external Redis (the CI job has no Redis service).
            // Since the host runs as Development, DI wired the Redis-backed ITokenBlacklist, which
            // OnTokenValidated calls on EVERY authenticated request — throwing at request time
            // (→ 500) when Redis is unreachable. Force the in-memory implementations so
            // authenticated flows work offline. (Last registration wins on resolution.)
            services.RemoveAll<ITokenBlacklist>();
            services.AddSingleton<ITokenBlacklist, InMemoryTokenBlacklist>();
            services.RemoveAll<IRetRegistry>();
            services.AddSingleton<IRetRegistry, InMemoryRetRegistry>();
            services.RemoveAll<ICacheService>();
            services.AddSingleton<ICacheService, InMemoryCacheService>();
        });
    }

    public async Task InitializeAsync()
    {
        // Start the Testcontainer
        await _dbContainer.StartAsync();

        // Run migrations on the database
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        // Stop the Testcontainer
        await _dbContainer.StopAsync();
    }
}
