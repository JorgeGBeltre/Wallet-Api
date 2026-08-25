using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.Email).IsUnique();
        builder.HasIndex(e => e.GoogleId).IsUnique();

        builder.Property(e => e.Email).HasMaxLength(255).IsRequired();
        builder.Property(e => e.Phone).HasMaxLength(32);
        builder.Property(e => e.FullName).HasMaxLength(255);
        builder.Property(e => e.PasswordHash).IsRequired();
        builder.Property(e => e.PasswordSalt).IsRequired();
        builder.Property(e => e.AccountStatus).HasMaxLength(32).HasDefaultValue("PENDING_VERIFICATION");
        builder.Property(e => e.EmailVerificationMethod).HasMaxLength(32);
        builder.Property(e => e.GoogleSubject).HasMaxLength(255);
        builder.Property(e => e.TermsVersion).HasMaxLength(32);
        builder.Property(e => e.PrivacyPolicyVersion).HasMaxLength(32);
        builder.Property(e => e.KycStatus).HasMaxLength(20).HasDefaultValue("PENDING");
        builder.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
        builder.Property(e => e.UpdatedAt).HasDefaultValueSql("NOW()");
    }
}
