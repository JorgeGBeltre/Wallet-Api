using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data.Configurations
{
    public class SignupSessionConfiguration : IEntityTypeConfiguration<SignupSession>
    {
        public void Configure(EntityTypeBuilder<SignupSession> builder)
        {
            builder.ToTable("signup_sessions");

            builder.HasKey(s => s.Id);

            builder.Property(s => s.SessionToken)
                .IsRequired()
                .HasMaxLength(128);

            builder.HasIndex(s => s.SessionToken)
                .IsUnique();

            builder.Property(s => s.Step)
                .IsRequired()
                .HasMaxLength(64);

            builder.Property(s => s.IpAddress)
                .HasMaxLength(64);

            builder.HasOne(s => s.User)
                .WithMany(u => u.SignupSessions)
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
