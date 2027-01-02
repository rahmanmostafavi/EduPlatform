using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminMfaRecoveryResultConfiguration : IEntityTypeConfiguration<AdminMfaRecoveryResult>
{
    public void Configure(EntityTypeBuilder<AdminMfaRecoveryResult> result)
    {
        result.ToTable("AdminMfaRecoveryResults", "identity");
        result.HasKey(x => x.Id);
        result.Property(x => x.Id).ValueGeneratedNever();
        result.Property(x => x.AdminAccountId).IsRequired();
        result.Property(x => x.HandleHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        result.HasIndex(x => x.HandleHash).IsUnique();
        result.HasIndex(x => x.ExpiresAt);
        result.Property(x => x.Ciphertext).HasColumnType("varbinary(max)").IsRequired();
        result.Property(x => x.Nonce).HasMaxLength(12).IsRequired();
        result.Property(x => x.Tag).HasMaxLength(16).IsRequired();
        result.Property(x => x.KeyId).HasMaxLength(100).IsRequired();
        result.Property(x => x.CreatedAt).IsRequired();
        result.Property(x => x.ExpiresAt).IsRequired();
        result.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.AdminAccountId).OnDelete(DeleteBehavior.Cascade);
    }
}
