using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CourseEntitlementConfiguration : IEntityTypeConfiguration<CourseEntitlement>
{
    public void Configure(EntityTypeBuilder<CourseEntitlement> entity)
    {
        entity.ToTable("CourseEntitlements", "commerce");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.CoursePurchaseId).IsRequired();
        entity.Property(x => x.StudentAccountId).IsRequired();
        entity.Property(x => x.CourseId).IsRequired();
        entity.Property(x => x.CourseVersionId).IsRequired();
        entity.Property(x => x.GrantedAt).IsRequired();

        entity.HasIndex(x => x.CoursePurchaseId).IsUnique();
        entity.HasIndex(x => new { x.StudentAccountId, x.CourseVersionId }).IsUnique();
        entity.HasIndex(x => new { x.StudentAccountId, x.CourseId });

        entity.HasOne<CoursePurchase>().WithMany().HasForeignKey(x => x.CoursePurchaseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StudentAccount>().WithMany().HasForeignKey(x => x.StudentAccountId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<CourseVersion>().WithMany().HasForeignKey(x => x.CourseVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
