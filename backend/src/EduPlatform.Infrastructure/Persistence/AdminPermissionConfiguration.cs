using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminPermissionConfiguration : IEntityTypeConfiguration<AdminPermission>
{
    public void Configure(EntityTypeBuilder<AdminPermission> permission)
    {
        permission.ToTable("AdminPermissions", "identity");
        permission.HasKey(x => x.Code);
        permission.Property(x => x.Code).HasMaxLength(100).IsRequired();
        permission.Property(x => x.Description).HasMaxLength(300).IsRequired();
        permission.Property(x => x.CreatedAt).IsRequired();
    }
}
