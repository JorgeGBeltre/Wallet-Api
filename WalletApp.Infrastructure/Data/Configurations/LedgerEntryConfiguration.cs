using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("ledger_entries");
        builder.HasKey(e => e.Id);

        builder.HasOne<User>()
               .WithMany()
               .HasForeignKey(e => e.UserId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.Currency).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Amount).HasPrecision(18, 6);
        builder.Property(e => e.EntryType).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Reference).HasMaxLength(255).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(255);

        // Unique reference → idempotent credits (e.g. one PayPal capture credits once).
        builder.HasIndex(e => e.Reference).IsUnique();
        builder.HasIndex(e => new { e.UserId, e.Currency });
    }
}
