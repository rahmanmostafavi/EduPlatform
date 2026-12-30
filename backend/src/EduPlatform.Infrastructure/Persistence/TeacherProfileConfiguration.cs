using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class TeacherProfileConfiguration : IEntityTypeConfiguration<TeacherProfile>
{
    public void Configure(EntityTypeBuilder<TeacherProfile> entity)
    {
        entity.ToTable("TeacherProfiles", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.DisplayName).HasMaxLength(120);
        entity.Property(x => x.Bio).HasMaxLength(2000);
        entity.Property(x => x.AvatarReference).HasMaxLength(500);
        entity.Property(x => x.IsPubliclyVisible).IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.Property(x => x.UpdatedAt).IsRequired();
        entity.HasIndex(x => new { x.IsPubliclyVisible, x.DisplayName });
    }
}
