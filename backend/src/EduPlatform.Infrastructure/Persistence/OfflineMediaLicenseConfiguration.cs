using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class OfflineMediaLicenseConfiguration : IEntityTypeConfiguration<OfflineMediaLicense>
{
    public void Configure(EntityTypeBuilder<OfflineMediaLicense> entity)
    {
        entity.ToTable("OfflineMediaLicenses", "commerce");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.CourseEntitlementId).IsRequired();
        entity.Property(x => x.StudentAccountId).IsRequired();
        entity.Property(x => x.DeviceId).HasMaxLength(128).IsRequired();
        entity.Property(x => x.DevicePublicKey).HasMaxLength(1024).IsUnicode(false).IsRequired(false);
        entity.Property(x => x.ProofNonceHash).HasMaxLength(64).IsUnicode(false).IsRequired(false);
        entity.Property(x => x.LicenseTokenHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        entity.Property(x => x.IssuedAt).IsRequired();
        entity.Property(x => x.ExpiresAt).IsRequired();
        entity.Property(x => x.RevokedAt);
        entity.HasIndex(x => x.LicenseTokenHash).IsUnique();
        entity.HasIndex(x => x.ProofNonceHash).IsUnique().HasFilter("[ProofNonceHash] IS NOT NULL");
        entity.HasIndex(x => new { x.StudentAccountId, x.DeviceId, x.RevokedAt });
        entity.HasIndex(x => new { x.StudentAccountId, x.RevokedAt, x.ExpiresAt });
        entity.HasIndex(x => new { x.CourseEntitlementId, x.DeviceId });
        entity.HasOne<CourseEntitlement>().WithMany().HasForeignKey(x => x.CourseEntitlementId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StudentAccount>().WithMany().HasForeignKey(x => x.StudentAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
