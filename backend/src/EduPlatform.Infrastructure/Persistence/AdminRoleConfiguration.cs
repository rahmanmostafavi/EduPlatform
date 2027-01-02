using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminRoleConfiguration : IEntityTypeConfiguration<AdminRole>
{
    public void Configure(EntityTypeBuilder<AdminRole> role)
    {
        role.ToTable("AdminRoles", "identity");
        role.HasKey(x => x.Id);
        role.Property(x => x.Id).ValueGeneratedNever();
        role.Property(x => x.Name).HasMaxLength(64).IsRequired();
        role.Property(x => x.NormalizedName).HasMaxLength(64).IsRequired();
        role.HasIndex(x => x.NormalizedName).IsUnique();
        role.Property(x => x.Description).HasMaxLength(500).IsRequired();
        role.Property(x => x.IsSystem).IsRequired();
        role.Property(x => x.CreatedAt).IsRequired();
    }
}
