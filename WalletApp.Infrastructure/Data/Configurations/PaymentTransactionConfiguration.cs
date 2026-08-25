using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("payment_transactions");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany()
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.TransactionReference).HasMaxLength(100).IsRequired();
        builder.Property(e => e.IdempotencyKey).HasMaxLength(255);
        builder.Property(e => e.Amount).HasPrecision(18, 6);
        builder.Property(e => e.Currency).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Status).HasConversion<int>().IsRequired();
        builder.Property(e => e.Provider).HasMaxLength(50).IsRequired();
        builder.Property(e => e.PaymentToken).HasMaxLength(255);
        builder.Property(e => e.ProviderTransactionId).HasMaxLength(255);
        builder.Property(e => e.FailureReason).HasMaxLength(500);
        builder.Property(e => e.Description).HasMaxLength(500);

        builder.HasIndex(e => e.TransactionReference).IsUnique();
        builder.HasIndex(e => e.IdempotencyKey);
        builder.HasIndex(e => new { e.UserId, e.Status });
    }
}
