using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminRolePermissionConfiguration : IEntityTypeConfiguration<AdminRolePermission>
{
    public void Configure(EntityTypeBuilder<AdminRolePermission> grant)
    {
        grant.ToTable("AdminRolePermissions", "identity");
        grant.HasKey(x => x.Id);
        grant.Property(x => x.Id).ValueGeneratedNever();
        grant.Property(x => x.PermissionCode).HasMaxLength(100).IsRequired();
        grant.Property(x => x.GrantedAt).IsRequired();
        grant.Property(x => x.RevocationReason).HasMaxLength(300);
        grant.HasIndex(x => new { x.RoleId, x.PermissionCode })
            .IsUnique()
            .HasFilter("[RevokedAt] IS NULL");
        grant.HasIndex(x => x.RevokedByAdminAccountId);
        grant.HasOne<AdminRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<AdminPermission>().WithMany().HasForeignKey(x => x.PermissionCode).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.GrantedByAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.RevokedByAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
