using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(e => e.Id);

        builder.HasOne<User>()
               .WithMany()
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.Provider).HasMaxLength(30).IsRequired();
        builder.Property(e => e.OrderId).HasMaxLength(255).IsRequired();
        builder.Property(e => e.CaptureId).HasMaxLength(255);
        builder.Property(e => e.Amount).HasPrecision(18, 6);
        builder.Property(e => e.Currency).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(20).IsRequired();
        builder.Property(e => e.FailureReason).HasMaxLength(255);

        // One row per provider order; lets the capture step find and finalize it.
        builder.HasIndex(e => e.OrderId).IsUnique();
        builder.HasIndex(e => new { e.UserId, e.Provider });
    }
}
