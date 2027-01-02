using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CheckoutIdempotencyRecordConfiguration : IEntityTypeConfiguration<CheckoutIdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<CheckoutIdempotencyRecord> entity)
    {
        entity.ToTable("CheckoutIdempotencyRecords", "commerce", table =>
        {
            table.HasCheckConstraint("CK_CheckoutIdempotencyRecords_HashLengths",
                "DATALENGTH([KeyHash]) = 32 AND DATALENGTH([RequestFingerprint]) = 32");
            table.HasCheckConstraint("CK_CheckoutIdempotencyRecords_Expiry",
                "[ExpiresAt] > [CreatedAt]");
        });

        entity.HasKey(x => x.KeyHash);
        entity.Property(x => x.KeyHash).HasColumnType("binary(32)").ValueGeneratedNever();
        entity.Property(x => x.RequestFingerprint).HasColumnType("binary(32)").IsRequired();
        entity.Property(x => x.StudentAccountId).IsRequired();
        entity.Property(x => x.CourseId).IsRequired();
        entity.Property(x => x.PurchaseId).IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.Property(x => x.ExpiresAt).IsRequired();

        entity.HasIndex(x => x.PurchaseId).IsUnique();
        entity.HasIndex(x => new { x.StudentAccountId, x.CourseId, x.ExpiresAt })
            .HasDatabaseName("IX_CheckoutIdempotencyRecords_Student_Course_Expiry");

        entity.HasOne<StudentAccount>().WithMany()
            .HasForeignKey(x => x.StudentAccountId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Course>().WithMany()
            .HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<CoursePurchase>().WithMany()
            .HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
    }
}
