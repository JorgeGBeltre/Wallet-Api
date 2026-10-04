using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Primitives;

namespace WalletApp.Infrastructure.Data;

/// <summary>
/// Application DbContext — implements IUnitOfWork.
/// Uses ApplyConfigurationsFromAssembly so entity configs stay in separate classes.
/// Automatically applies snake_case naming conventions and global Soft Delete query filters.
/// Automatically populates audit fields on SaveChanges.
/// </summary>
public class ApplicationDbContext : DbContext, IUnitOfWork
{
    private readonly IPublisher _publisher;
    private readonly ICurrentUserProvider? _currentUserProvider;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        IPublisher publisher,
        ICurrentUserProvider? currentUserProvider = null) : base(options)
    {
        _publisher = publisher;
        _currentUserProvider = currentUserProvider;
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<SignupSession> SignupSessions => Set<SignupSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Automatically applies all IEntityTypeConfiguration<T> found in this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // Apply global configuration for AuditableEntity and conventions
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entity.ClrType;

            // Apply global query filter for Soft Delete
            if (typeof(AuditableEntity).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasQueryFilter(GetSoftDeleteFilter(clrType));
                
                // Configure audit fields constraints
                modelBuilder.Entity(clrType)
                    .Property(nameof(AuditableEntity.CreatedBy))
                    .HasMaxLength(255)
                    .IsRequired();

                modelBuilder.Entity(clrType)
                    .Property(nameof(AuditableEntity.UpdatedBy))
                    .HasMaxLength(255);

                modelBuilder.Entity(clrType)
                    .Property(nameof(AuditableEntity.DeletedBy))
                    .HasMaxLength(255);
            }

            // --- Naming Conventions (snake_case, pk, fk, ix, uq) ---
            var tableName = entity.GetTableName();
            if (tableName != null)
            {
                tableName = ToSnakeCase(tableName);
                entity.SetTableName(tableName);
            }

            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }

            foreach (var key in entity.GetKeys())
            {
                if (key.IsPrimaryKey())
                {
                    key.SetName($"pk_{tableName}");
                }
                else
                {
                    var keyName = key.GetName();
                    if (keyName != null) key.SetName(ToSnakeCase(keyName));
                }
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                var principalTable = fk.PrincipalEntityType.GetTableName();
                var fkProperties = string.Join("_", fk.Properties.Select(p => p.Name));
                fk.SetConstraintName($"fk_{tableName}_{ToSnakeCase(principalTable ?? "")}_{ToSnakeCase(fkProperties)}");
            }

            foreach (var index in entity.GetIndexes())
            {
                var indexProperties = string.Join("_", index.Properties.Select(p => p.Name));
                if (index.IsUnique)
                {
                    index.SetDatabaseName($"uq_{tableName}_{ToSnakeCase(indexProperties)}");
                }
                else
                {
                    index.SetDatabaseName($"ix_{tableName}_{ToSnakeCase(indexProperties)}");
                }
            }
        }

        // Seed Roles, Permissions, SystemSettings, and a Default Administrator User
        SeedDatabase(modelBuilder);
    }

    private static LambdaExpression GetSoftDeleteFilter(Type entityType)
    {
        var parameter = Expression.Parameter(entityType, "e");
        var property = Expression.Property(parameter, nameof(AuditableEntity.IsDeleted));
        var notExpression = Expression.Not(property); // !e.IsDeleted
        return Expression.Lambda(notExpression, parameter);
    }

    private static string ToSnakeCase(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var sb = new StringBuilder();
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && !char.IsUpper(input[i - 1]) && input[i - 1] != '_')
                {
                    sb.Append('_');
                }
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Overridden SaveChangesAsync that populates audit fields and intercepts deletions for Soft Delete.
    /// Dispatches domain events after database transaction commits.
    /// </summary>
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserProvider?.UserId ?? "System";
        var utcNow = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = utcNow;
                    entry.Entity.CreatedBy = currentUserId;
                    entry.Entity.IsDeleted = false;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = utcNow;
                    entry.Entity.UpdatedBy = currentUserId;
                    break;

                case EntityState.Deleted:
                    // Convert hard delete to soft delete
                    entry.State = EntityState.Modified;
                    entry.Entity.IsDeleted = true;
                    entry.Entity.DeletedAt = utcNow;
                    entry.Entity.DeletedBy = currentUserId;
                    break;
            }
        }

        // Collect domain events from aggregate roots and persist them to the
        // transactional Outbox in the SAME transaction as the state change.
        // A background worker (OutboxProcessor) dispatches them asynchronously.
        var domainEvents = ChangeTracker
            .Entries<Entity>()
            .Select(e => e.Entity)
            .Where(e => e.GetDomainEvents().Count > 0)
            .SelectMany(e =>
            {
                var events = e.GetDomainEvents();
                e.ClearDomainEvents();
                return events;
            })
            .ToList();

        if (domainEvents.Count > 0)
        {
            var outboxMessages = domainEvents.Select(domainEvent => new OutboxMessage
            {
                Id = domainEvent.Id,
                Type = domainEvent.GetType().AssemblyQualifiedName!,
                Content = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                OccurredOnUtc = domainEvent.OccurredOn
            });

            Set<OutboxMessage>().AddRange(outboxMessages);
        }

        return await base.SaveChangesAsync(cancellationToken);
    }

    // Fixed, deterministic timestamp for all seeded rows. Using a static value
    // (instead of the AuditableEntity.CreatedAt = DateTime.UtcNow default) keeps the
    // model identical on every build, avoiding EF's PendingModelChangesWarning that
    // otherwise makes Database.Migrate() throw on startup.
    private static readonly DateTime SeedTimestamp =
        new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static void SeedDatabase(ModelBuilder modelBuilder)
    {
        // 1. Seed Roles
        var adminRole = new Role { Name = "Administrator", Description = "System Administrator with full access", CreatedAt = SeedTimestamp };
        var userRole = new Role { Name = "User", Description = "Standard end user", CreatedAt = SeedTimestamp };
        var merchantRole = new Role { Name = "Merchant", Description = "Merchant client receiving payouts", CreatedAt = SeedTimestamp };

        // Force IDs for seeding
        SetProperty(adminRole, nameof(Entity.Id), Guid.Parse("65a8df2d-e2d6-4447-9759-994c502b4d1b"));
        SetProperty(userRole, nameof(Entity.Id), Guid.Parse("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"));
        SetProperty(merchantRole, nameof(Entity.Id), Guid.Parse("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"));

        modelBuilder.Entity<Role>().HasData(adminRole, userRole, merchantRole);

        // 2. Seed Permissions
        var permissions = new List<Permission>
        {
            new() { Name = "users:read", Description = "View users" },
            new() { Name = "users:write", Description = "Create/update/delete users" },
            new() { Name = "wallets:read", Description = "View wallet balance and addresses" },
            new() { Name = "wallets:write", Description = "Generate and configure wallets" },
            new() { Name = "transactions:create", Description = "Execute crypto or remittance transactions" },
            new() { Name = "system:settings", Description = "Manage system settings" }
        };

        var pIds = new[]
        {
            "d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd",
            "59fa0f9d-1fb2-473d-82d3-982d921b764c",
            "c2c1a84f-d890-482a-a9cb-b289c02d1847",
            "f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf",
            "8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7",
            "ee960d70-349f-4318-8a8b-df2a2cc869a2"
        };

        for (int i = 0; i < permissions.Count; i++)
        {
            SetProperty(permissions[i], nameof(Entity.Id), Guid.Parse(pIds[i]));
            permissions[i].CreatedAt = SeedTimestamp;
        }

        modelBuilder.Entity<Permission>().HasData(permissions.ToArray());

        // 3. Seed RolePermissions (Admin gets all permissions, User gets wallet read and transactions create)
        var rpList = new List<RolePermission>();
        var rpGuidSeed = 1000;
        foreach (var p in permissions)
        {
            var rp = new RolePermission
            {
                RoleId = adminRole.Id,
                PermissionId = p.Id,
                CreatedAt = SeedTimestamp
            };
            SetProperty(rp, nameof(Entity.Id), Guid.Parse($"00000000-0000-0000-0000-00000000{rpGuidSeed++}"));
            rpList.Add(rp);
        }

        // Standard user permissions
        var userPerms = permissions.Where(p => p.Name == "wallets:read" || p.Name == "transactions:create");
        foreach (var p in userPerms)
        {
            var rp = new RolePermission
            {
                RoleId = userRole.Id,
                PermissionId = p.Id,
                CreatedAt = SeedTimestamp
            };
            SetProperty(rp, nameof(Entity.Id), Guid.Parse($"00000000-0000-0000-0000-00000000{rpGuidSeed++}"));
            rpList.Add(rp);
        }

        modelBuilder.Entity<RolePermission>().HasData(rpList.ToArray());

        // 4. Seed SystemSettings
        var settingFee = new SystemSetting
        {
            Key = "RemittanceFeePercentage",
            Value = "1.5",
            Description = "Percentage fee applied to remittances.",
            CreatedAt = SeedTimestamp
        };
        SetProperty(settingFee, nameof(Entity.Id), Guid.Parse("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"));

        var settingMaxLogins = new SystemSetting
        {
            Key = "MaxFailedLoginAttempts",
            Value = "5",
            Description = "Max failed login attempts before locking account.",
            CreatedAt = SeedTimestamp
        };
        SetProperty(settingMaxLogins, nameof(Entity.Id), Guid.Parse("4ab8df2d-eb32-44df-99ab-c2d1b7654312"));

        modelBuilder.Entity<SystemSetting>().HasData(settingFee, settingMaxLogins);

        // 5. Seed Default Admin User
        var adminUser = new User
        {
            Email = "admin@walletapp.com",
            Phone = "+18095550000",
            FullName = "System Administrator",
            PasswordHash = "V+4TB0rPChg9PZDtiFrGOly+O/RMrJSA62/pfYFgjmg=", // Argon2id hash for Admin@123!
            PasswordSalt = new byte[] { 0xA, 0xB, 0xC, 0xD, 0xE, 0xF, 0x1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8, 0x9, 0x0 },
            KycStatus = "APPROVED",
            AccountStatus = "ACTIVE",
            EmailVerified = true,
            PhoneVerified = true,
            TermsAccepted = true,
            WalletActivated = true,
            IsActive = true,
            IsLocked = false,
            CreatedAt = SeedTimestamp
        };
        SetProperty(adminUser, nameof(Entity.Id), Guid.Parse("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"));
        modelBuilder.Entity<User>().HasData(adminUser);

        // 6. Seed UserRole for Admin User
        var adminUserRole = new UserRole
        {
            UserId = adminUser.Id,
            RoleId = adminRole.Id,
            CreatedAt = SeedTimestamp
        };
        SetProperty(adminUserRole, nameof(Entity.Id), Guid.Parse("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"));
        modelBuilder.Entity<UserRole>().HasData(adminUserRole);
    }

    private static void SetProperty<T>(T obj, string name, object val)
    {
        var prop = typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
        if (prop != null && prop.CanWrite)
        {
            prop.SetValue(obj, val);
        }
        else
        {
            // Try field backup (like Entity.Id which might have private setter)
            var field = typeof(T).GetField($"<{name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(obj, val);
            }
            else
            {
                // Try parent type Entity backing field
                var parentField = typeof(Entity).GetField($"<{name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
                parentField?.SetValue(obj, val);
            }
        }
    }
}
