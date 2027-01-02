using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminSessionConfiguration : IEntityTypeConfiguration<AdminSession>
{
    public void Configure(EntityTypeBuilder<AdminSession> session)
    {
        session.ToTable("AdminSessions", "identity");
        session.HasKey(x => x.Id);
        session.Property(x => x.Id).ValueGeneratedNever();
        session.Property(x => x.AdminAccountId).IsRequired();
        session.Property(x => x.TokenFamilyId).IsRequired();
        session.Property(x => x.RefreshTokenHash).HasMaxLength(64).IsRequired();
        session.HasIndex(x => x.RefreshTokenHash).IsUnique();
        session.HasIndex(x => new { x.AdminAccountId, x.RevokedAt, x.LastActivityAt });
        session.Property(x => x.CreatedAt).IsRequired();
        session.Property(x => x.LastActivityAt).IsRequired();
        session.Property(x => x.RefreshTokenExpiresAt).IsRequired();
        session.Property(x => x.DeviceLabel).HasMaxLength(120);
        session.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();
        session.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
