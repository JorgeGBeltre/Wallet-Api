using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Type).HasMaxLength(500).IsRequired();
        builder.Property(e => e.Content).IsRequired();
        builder.Property(e => e.OccurredOnUtc).IsRequired();

        // Worker scans for not-yet-processed messages.
        builder.HasIndex(e => e.ProcessedOnUtc);
    }
}

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Key).HasMaxLength(255).IsRequired();
        builder.Property(e => e.Endpoint).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ResponseBody).IsRequired();
        builder.Property(e => e.ContentType).HasMaxLength(100);

        builder.HasIndex(e => e.Key).IsUnique();
    }
}

public sealed class OtpCodeConfiguration : IEntityTypeConfiguration<OtpCode>
{
    public void Configure(EntityTypeBuilder<OtpCode> builder)
    {
        builder.ToTable("otp_codes");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany(u => u.OtpCodes)
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.CodeHash).IsRequired();
        builder.Property(e => e.Purpose).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(e => e.IpAddress).HasMaxLength(45);

        builder.HasIndex(e => new { e.UserId, e.Purpose, e.ExpiresAt });
    }
}

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("transactions");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.FromWallet)
               .WithMany(w => w.Transactions)
               .HasForeignKey(e => e.FromWalletId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.Property(e => e.ToAddress).HasMaxLength(255).IsRequired();
        builder.Property(e => e.Amount).HasPrecision(28, 18).IsRequired();
        builder.Property(e => e.Fee).HasPrecision(28, 18);
        builder.Property(e => e.BlockchainTxHash).HasMaxLength(255);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20)
               .HasDefaultValue(Domain.Enums.TransactionStatus.Pending);
        builder.Property(e => e.BlockchainNetwork).HasMaxLength(30);
        builder.Property(e => e.MonCashReference).HasMaxLength(255);
        builder.Property(e => e.MonCashStatus).HasMaxLength(30);
        builder.Property(e => e.HtgAmount).HasPrecision(20, 4);
        builder.Property(e => e.ExchangeRate).HasPrecision(20, 6);

        builder.HasIndex(e => e.BlockchainTxHash);
        builder.HasIndex(e => new { e.Status, e.CreatedAt });
        builder.HasIndex(e => e.ToAddress);
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany(u => u.Sessions)
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.RefreshTokenHash).IsRequired();
        builder.Property(e => e.DeviceId).HasMaxLength(255);
        builder.Property(e => e.DeviceName).HasMaxLength(255);
        builder.Property(e => e.IpAddress).HasMaxLength(45);

        builder.HasIndex(e => new { e.UserId, e.IsActive, e.ExpiresAt });
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Action).HasMaxLength(100).IsRequired();
        builder.Property(e => e.ResourceType).HasMaxLength(50);
        builder.Property(e => e.ResourceId).HasMaxLength(255);
        builder.Property(e => e.IpAddress).HasMaxLength(45);
        builder.Property(e => e.Severity).HasMaxLength(20).HasDefaultValue("INFO");

        builder.HasIndex(e => e.CreatedAt);
        builder.HasIndex(e => new { e.UserId, e.CreatedAt });
    }
}

public sealed class CardConfiguration : IEntityTypeConfiguration<Card>
{
    public void Configure(EntityTypeBuilder<Card> builder)
    {
        builder.ToTable("cards");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany(u => u.Cards)
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.CardholderName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Last4Digits).HasMaxLength(4).IsRequired();
        builder.Property(e => e.CardToken).HasMaxLength(64).IsRequired();
        builder.HasIndex(e => e.CardToken).IsUnique();
        builder.Property(e => e.ExpirationMonth).HasMaxLength(2).IsRequired();
        builder.Property(e => e.ExpirationYear).HasMaxLength(4).IsRequired();
        builder.Property(e => e.CardType).HasMaxLength(20).HasDefaultValue("VISA");
        builder.Property(e => e.CardCategory).HasMaxLength(10).HasDefaultValue("DEBIT");
        builder.Property(e => e.BillingAddress).HasMaxLength(500);
    }
}
