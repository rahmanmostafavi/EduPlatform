using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminRecoveryCodeConfiguration : IEntityTypeConfiguration<AdminRecoveryCode>
{
    public void Configure(EntityTypeBuilder<AdminRecoveryCode> code)
    {
        code.ToTable("AdminRecoveryCodes", "identity");
        code.HasKey(x => x.Id);
        code.Property(x => x.Id).ValueGeneratedNever();
        code.Property(x => x.AdminAccountId).IsRequired();
        code.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
        code.HasIndex(x => x.CodeHash).IsUnique();
        code.HasIndex(x => new { x.AdminAccountId, x.ConsumedAt });
        code.Property(x => x.CreatedAt).IsRequired();
        code.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
