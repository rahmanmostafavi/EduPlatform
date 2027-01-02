using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminAccountConfiguration : IEntityTypeConfiguration<AdminAccount>
{
    public void Configure(EntityTypeBuilder<AdminAccount> account)
    {
        account.ToTable("AdminAccounts", "identity");
        account.HasKey(x => x.Id);
        account.Property(x => x.Id).ValueGeneratedNever();
        account.Property(x => x.Username).HasMaxLength(64).IsRequired();
        account.Property(x => x.NormalizedUsername).HasMaxLength(64).IsRequired();
        account.HasIndex(x => x.NormalizedUsername).IsUnique();
        account.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
        account.Property(x => x.Status).HasConversion<int>().IsRequired();
        account.Property(x => x.TotpSecretEncrypted).HasMaxLength(512);
        account.Property(x => x.CreatedAt).IsRequired();
        account.Property(x => x.UpdatedAt).IsRequired();
        account.Property(x => x.LastTotpAcceptedStep);
        account.Property(x => x.TotpReplacementSecretEncrypted).HasMaxLength(512);
        account.Property(x => x.TotpReplacementExpiresAt);
        account.Property(x => x.TotpReplacementRecoveryHandleHash).HasMaxLength(64).IsUnicode(false);
        account.Property(x => x.FailedSignInAttempts).HasDefaultValue(0).IsRequired();
        account.Property(x => x.LockedOutUntil);
        account.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();
    }
}
