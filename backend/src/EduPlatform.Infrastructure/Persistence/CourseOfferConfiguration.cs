using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CourseOfferConfiguration : IEntityTypeConfiguration<CourseOffer>
{
    public void Configure(EntityTypeBuilder<CourseOffer> entity)
    {
        entity.ToTable("CourseOffers", "commerce", table =>
        {
            table.HasCheckConstraint("CK_CourseOffers_ListPrice", "[ListPriceAmount] > 0");
            table.HasCheckConstraint("CK_CourseOffers_Discount", "[DiscountAmount] >= 0 AND [DiscountAmount] <= [ListPriceAmount]");
            table.HasCheckConstraint("CK_CourseOffers_TeacherShare", "[TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000");
            table.HasCheckConstraint("CK_CourseOffers_Currency", "[CurrencyCode] = 'IRR'");
        });
        entity.HasKey(x => x.CourseId);
        entity.Property(x => x.CourseId).ValueGeneratedNever();
        entity.Property(x => x.CourseVersionId).IsRequired();
        entity.Property(x => x.CurrencyCode).HasColumnType("char(3)").IsRequired();
        entity.Property(x => x.ListPriceAmount).IsRequired();
        entity.Property(x => x.DiscountAmount).IsRequired();
        entity.Property(x => x.TeacherRevenueShareBasisPoints).IsRequired();
        entity.Property(x => x.IsAvailable).IsRequired();
        entity.Property(x => x.UpdatedAt).IsRequired();
        entity.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();
        entity.HasIndex(x => x.CourseVersionId).IsUnique();
        entity.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<CourseVersion>().WithMany().HasForeignKey(x => x.CourseVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
