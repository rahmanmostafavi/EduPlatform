using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> entity)
    {
        entity.ToTable("Courses", "content");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.OwnerTeacherId).IsRequired();
        entity.Property(x => x.SubjectCode).HasMaxLength(80).IsRequired();
        entity.Property(x => x.GradeLevel).IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.Property(x => x.UpdatedAt).IsRequired();
        entity.Property(x => x.IsArchived).IsRequired();
        entity.HasIndex(x => new { x.IsArchived, x.GradeLevel, x.SubjectCode });
        entity.HasOne(x => x.TeacherProfile)
            .WithMany()
            .HasForeignKey(x => x.OwnerTeacherId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(x => x.Versions).WithOne().HasForeignKey("CourseId").OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(x => x.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class CourseVersionConfiguration : IEntityTypeConfiguration<CourseVersion>
{
    public void Configure(EntityTypeBuilder<CourseVersion> entity)
    {
        entity.ToTable("CourseVersions", "content");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.VersionNumber).IsRequired();
        entity.Property(x => x.SubjectCode).HasMaxLength(80).IsRequired();
        entity.Property(x => x.GradeLevel).IsRequired();
        entity.Property(x => x.Title).HasMaxLength(160).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(3000).IsRequired();
        entity.Property(x => x.Status).HasConversion<int>().IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.Property(x => x.UpdatedAt).IsRequired();
        entity.Property(x => x.ReviewFeedback).HasMaxLength(2000);
        entity.HasIndex("CourseId", nameof(CourseVersion.VersionNumber)).IsUnique();
        entity.HasIndex("CourseId", nameof(CourseVersion.Status));
        entity.HasMany(x => x.Sections).WithOne().HasForeignKey("CourseVersionId").OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(x => x.Sections).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class CourseSectionConfiguration : IEntityTypeConfiguration<CourseSection>
{
    public void Configure(EntityTypeBuilder<CourseSection> entity)
    {
        entity.ToTable("CourseSections", "content");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.Title).HasMaxLength(160).IsRequired();
        entity.Property(x => x.SortOrder).IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.HasIndex("CourseVersionId", nameof(CourseSection.SortOrder)).IsUnique();
        entity.HasMany(x => x.Lessons).WithOne().HasForeignKey("CourseSectionId").OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(x => x.Lessons).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class CourseLessonConfiguration : IEntityTypeConfiguration<CourseLesson>
{
    public void Configure(EntityTypeBuilder<CourseLesson> entity)
    {
        entity.ToTable("CourseLessons", "content");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.Title).HasMaxLength(160).IsRequired();
        entity.Property(x => x.ContentKind).HasConversion<int>().IsRequired();
        entity.Property(x => x.TextContent).HasColumnType("nvarchar(max)");
        entity.Property(x => x.AssetReference).HasMaxLength(500);
        entity.Property(x => x.SortOrder).IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.HasIndex("CourseSectionId", nameof(CourseLesson.SortOrder)).IsUnique();
    }
}
