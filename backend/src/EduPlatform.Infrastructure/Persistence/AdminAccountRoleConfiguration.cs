using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminAccountRoleConfiguration : IEntityTypeConfiguration<AdminAccountRole>
{
    public void Configure(EntityTypeBuilder<AdminAccountRole> assignment)
    {
        assignment.ToTable("AdminAccountRoles", "identity");
        assignment.HasKey(x => x.Id);
        assignment.Property(x => x.Id).ValueGeneratedNever();
        assignment.Property(x => x.AssignedAt).IsRequired();
        assignment.Property(x => x.RevocationReason).HasMaxLength(300);
        assignment.HasIndex(x => new { x.AdminAccountId, x.RoleId })
            .IsUnique()
            .HasFilter("[RevokedAt] IS NULL");
        assignment.HasIndex(x => new { x.RoleId, x.RevokedAt });
        assignment.HasIndex(x => x.RevokedByAdminAccountId);
        assignment.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<AdminRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.AssignedByAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.RevokedByAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
