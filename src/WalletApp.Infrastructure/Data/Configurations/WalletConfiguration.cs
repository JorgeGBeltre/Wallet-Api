using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("wallets");
        builder.HasKey(e => e.Id);

        builder.HasOne(e => e.User)
               .WithMany(u => u.Wallets)
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(e => e.WalletName).HasMaxLength(100).HasDefaultValue("Wallet 01");
        builder.Property(e => e.PublicAddress).HasMaxLength(255).IsRequired();
        builder.Property(e => e.EncryptedPrivateKey).IsRequired();
        builder.Property(e => e.KeyVaultKeyId).HasMaxLength(500);
        builder.Property(e => e.BlockchainNetwork).HasMaxLength(30).IsRequired();
        builder.Property(e => e.DerivationPath).HasMaxLength(100);
    }
}
