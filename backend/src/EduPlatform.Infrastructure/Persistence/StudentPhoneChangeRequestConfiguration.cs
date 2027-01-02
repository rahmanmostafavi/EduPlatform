using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class StudentPhoneChangeRequestConfiguration
    : IEntityTypeConfiguration<StudentPhoneChangeRequest>
{
    public void Configure(EntityTypeBuilder<StudentPhoneChangeRequest> request)
    {
        request.ToTable("StudentPhoneChangeRequests", "identity", table =>
        {
            table.HasCheckConstraint("CK_StudentPhoneChangeRequests_Status",
                "[Status] IN (1, 2, 3, 4, 5)");
            table.HasCheckConstraint("CK_StudentPhoneChangeRequests_Expiry",
                "[ExpiresAt] > [RequestedAt]");
            table.HasCheckConstraint("CK_StudentPhoneChangeRequests_PhoneNumbers",
                "[CurrentPhoneNumberE164] <> [NewPhoneNumberE164]");
        });

        request.HasKey(x => x.Id);
        request.Property(x => x.Id).ValueGeneratedNever();
        request.Property(x => x.StudentAccountId).IsRequired();
        request.Property(x => x.CurrentPhoneNumberE164).HasMaxLength(13).IsRequired();
        request.Property(x => x.NewPhoneNumberE164).HasMaxLength(13).IsRequired();
        request.Property(x => x.InitiatingSessionId).IsRequired();
        request.Property(x => x.DeviceLabel).HasMaxLength(120);
        request.Property(x => x.RequestedAt).IsRequired();
        request.Property(x => x.ExpiresAt).IsRequired();
        request.Property(x => x.Status).HasConversion<int>().IsRequired();
        request.Property(x => x.ResolvedAt);

        request.HasOne<StudentAccount>()
            .WithMany()
            .HasForeignKey(x => x.StudentAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        request.HasIndex(x => x.StudentAccountId)
            .IsUnique()
            .HasFilter("[Status] = 1");
        request.HasIndex(x => x.NewPhoneNumberE164)
            .IsUnique()
            .HasFilter("[Status] = 1");
        request.HasIndex(x => new { x.StudentAccountId, x.RequestedAt });
        request.HasIndex(x => new { x.Status, x.ExpiresAt });
    }
}
