using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminRolePermissionConfiguration : IEntityTypeConfiguration<AdminRolePermission>
{
    public void Configure(EntityTypeBuilder<AdminRolePermission> grant)
    {
        grant.ToTable("AdminRolePermissions", "identity");
        grant.HasKey(x => new { x.RoleId, x.PermissionCode });
        grant.Property(x => x.PermissionCode).HasMaxLength(100).IsRequired();
        grant.Property(x => x.CreatedAt).IsRequired();
        grant.HasOne<AdminRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<AdminPermission>().WithMany().HasForeignKey(x => x.PermissionCode).OnDelete(DeleteBehavior.Restrict);
    }
}
