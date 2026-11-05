using Microsoft.EntityFrameworkCore;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Data;

namespace WalletApp.API.Services;

/// <summary>
/// Idempotent bootstrapper for the initial Administrator account configured via .env
/// (BootstrapAdmin:Email / BootstrapAdmin:Password). Replaces the hardcoded EF seed user.
/// No-op when credentials are unset or still contain placeholder values.
/// </summary>
public static class BootstrapAdminInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        var email = configuration["BootstrapAdmin:Email"]?.Trim().ToLowerInvariant();
        var password = configuration["BootstrapAdmin:Password"];

        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password) ||
            email.StartsWith("change_me", StringComparison.OrdinalIgnoreCase) ||
            password.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("BootstrapAdminInitializer");
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var walletRepo = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var walletService = scope.ServiceProvider.GetRequiredService<IWalletService>();
        var argon2 = scope.ServiceProvider.GetRequiredService<IArgon2Service>();

        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == "Administrator");
        if (adminRole is null)
        {
            adminRole = new Role
            {
                Name = "Administrator",
                Description = "System Administrator with full access"
            };
            await db.Roles.AddAsync(adminRole);
            await db.SaveChangesAsync();
        }

        var fullName = configuration["BootstrapAdmin:FullName"]?.Trim();
        if (string.IsNullOrWhiteSpace(fullName))
            fullName = "System Administrator";

        var phone = configuration["BootstrapAdmin:Phone"]?.Trim();
        var resetPassword = configuration.GetValue("BootstrapAdmin:ResetPasswordOnStartup", false);

        var existingUser = await userRepo.GetByEmailAsync(email);
        if (existingUser is null)
        {
            var salt = argon2.GenerateSalt();
            var hash = argon2.HashPassword(password, salt);
            var adminUser = new User
            {
                Email = email,
                Phone = string.IsNullOrWhiteSpace(phone) ? string.Empty : phone,
                FullName = fullName,
                PasswordHash = hash,
                PasswordSalt = salt,
                KycStatus = "APPROVED",
                AccountStatus = "ACTIVE",
                EmailVerified = true,
                PhoneVerified = !string.IsNullOrWhiteSpace(phone),
                TermsAccepted = true,
                WalletActivated = true,
                IsActive = true,
                IsLocked = false
            };

            await db.Users.AddAsync(adminUser);
            await db.UserRoles.AddAsync(new UserRole
            {
                UserId = adminUser.Id,
                RoleId = adminRole.Id
            });
            await db.SaveChangesAsync();

            await walletService.CreateHdWalletsForUserAsync(adminUser);
            logger.LogInformation("Bootstrapped Administrator account for {Email}.", email);
        }
        else
        {
            bool modified = false;

            if (!existingUser.UserRoles.Any(ur => ur.RoleId == adminRole.Id))
            {
                await db.UserRoles.AddAsync(new UserRole
                {
                    UserId = existingUser.Id,
                    RoleId = adminRole.Id
                });
                modified = true;
            }

            bool invalidStoredHash = string.IsNullOrWhiteSpace(existingUser.PasswordHash) ||
                !Convert.TryFromBase64String(existingUser.PasswordHash, new Span<byte>(new byte[128]), out _);

            if (resetPassword || invalidStoredHash)
            {
                var salt = argon2.GenerateSalt();
                var hash = argon2.HashPassword(password, salt);
                existingUser.PasswordHash = hash;
                existingUser.PasswordSalt = salt;
                modified = true;
            }

            if (!existingUser.IsActive || existingUser.AccountStatus != "ACTIVE" || !existingUser.EmailVerified)
            {
                existingUser.IsActive = true;
                existingUser.AccountStatus = "ACTIVE";
                existingUser.EmailVerified = true;
                existingUser.TermsAccepted = true;
                modified = true;
            }

            if (modified)
            {
                await db.SaveChangesAsync();
                logger.LogInformation("Updated Administrator role/state for {Email}.", email);
            }

            var wallets = await walletRepo.GetByUserIdAsync(existingUser.Id);
            if (!wallets.Any())
            {
                await walletService.CreateHdWalletsForUserAsync(existingUser);
            }
        }
    }
}
