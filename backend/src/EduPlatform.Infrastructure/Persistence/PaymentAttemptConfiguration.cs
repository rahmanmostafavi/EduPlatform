using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace EduPlatform.Infrastructure.Persistence;
public sealed class PaymentAttemptConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> e)
    {
        e.ToTable("PaymentAttempts","commerce"); e.HasKey(x=>x.Id); e.Property(x=>x.Id).ValueGeneratedNever();
        e.Property(x=>x.ProviderCode).HasMaxLength(40).IsRequired(); e.Property(x=>x.IdempotencyKey).HasMaxLength(100).IsRequired();
        e.Property(x=>x.ProviderPaymentReference).HasMaxLength(200); e.Property(x=>x.RedirectUrl).HasMaxLength(2048);
        e.Property(x=>x.Status).HasConversion<int>().IsRequired(); e.Property(x=>x.FailureCode).HasMaxLength(100);
        e.Property(x=>x.LastInquiryOutcome).HasMaxLength(30); e.Property(x=>x.LastInquiryErrorCode).HasMaxLength(100);
        e.HasIndex(x=>new{x.InquiryLeaseUntil,x.NextInquiryAt});
        e.HasIndex(x=>new{x.ProviderCode,x.IdempotencyKey}).IsUnique();
        e.HasIndex(x=>new{x.ProviderCode,x.ProviderPaymentReference}).IsUnique().HasFilter("[ProviderPaymentReference] IS NOT NULL");
        e.HasIndex(x=>new{x.CoursePurchaseId,x.CreatedAt});
        e.HasIndex(x=>new{x.Status,x.NextInquiryAt});
        e.HasOne<CoursePurchase>().WithMany().HasForeignKey(x=>x.CoursePurchaseId).OnDelete(DeleteBehavior.Restrict);
    }
}
