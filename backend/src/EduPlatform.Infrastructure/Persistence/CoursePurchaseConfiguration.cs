using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CoursePurchaseConfiguration : IEntityTypeConfiguration<CoursePurchase>
{
    public void Configure(EntityTypeBuilder<CoursePurchase> entity)
    {
        entity.ToTable("CoursePurchases", "commerce", table =>
        {
            table.HasCheckConstraint("CK_CoursePurchases_TeacherRevenueShare",
                "[TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.StudentAccountId).IsRequired();
        entity.Property(x => x.CourseId).IsRequired();
        entity.Property(x => x.CourseVersionId).IsRequired();
        entity.Property(x => x.TeacherId).IsRequired();
        entity.Property(x => x.CourseTitle).HasMaxLength(160).IsRequired();
        entity.Property(x => x.CourseVersionNumber).IsRequired();
        entity.Property(x => x.CurrencyCode).HasColumnType("char(3)").IsRequired();
        entity.Property(x => x.ListPriceAmount).IsRequired();
        entity.Property(x => x.DiscountAmount).IsRequired();
        entity.Property(x => x.AmountDue).IsRequired();
        entity.Property(x => x.TeacherRevenueShareBasisPoints).IsRequired();
        entity.Property(x => x.Status).HasConversion<int>().IsRequired();
        entity.Property(x => x.CreatedAt).IsRequired();
        entity.Property(x => x.PaymentProviderCode).HasMaxLength(40);
        entity.Property(x => x.ProviderTransactionReference).HasMaxLength(200);
        entity.Property(x => x.GatewayFeeAmount);

        entity.HasIndex(x => new { x.StudentAccountId, x.CreatedAt });
        entity.HasIndex(x => new { x.CourseId, x.CourseVersionId });
        entity.HasIndex(x => new { x.StudentAccountId, x.CourseVersionId })
            .IsUnique().HasFilter("[Status] IN (1, 2)");
        entity.HasIndex(x => new { x.PaymentProviderCode, x.ProviderTransactionReference })
            .IsUnique().HasFilter("[PaymentProviderCode] IS NOT NULL AND [ProviderTransactionReference] IS NOT NULL");

        entity.HasOne<StudentAccount>().WithMany().HasForeignKey(x => x.StudentAccountId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<CourseVersion>().WithMany().HasForeignKey(x => x.CourseVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
