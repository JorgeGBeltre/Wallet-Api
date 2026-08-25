using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> builder)
    {
        builder.ToTable("payment_methods");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany()
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.PaymentToken).HasMaxLength(255).IsRequired();
        builder.Property(e => e.CardBrand).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Last4).HasMaxLength(4).IsRequired();
        builder.Property(e => e.ExpirationMonth).HasMaxLength(2).IsRequired();
        builder.Property(e => e.ExpirationYear).HasMaxLength(4).IsRequired();
        builder.Property(e => e.CardholderName).HasMaxLength(150);
        builder.Property(e => e.Provider).HasMaxLength(50).IsRequired();
        builder.Property(e => e.ProviderCustomerId).HasMaxLength(255);
        builder.Property(e => e.ProviderPaymentMethodId).HasMaxLength(255);
        builder.Property(e => e.IsDefault).HasDefaultValue(false);
        builder.Property(e => e.IsActive).HasDefaultValue(true);

        builder.HasIndex(e => e.PaymentToken);
        builder.HasIndex(e => new { e.UserId, e.IsActive });
    }
}
