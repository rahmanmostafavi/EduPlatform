using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class OtpChallengeConfiguration : IEntityTypeConfiguration<OtpChallenge>
{
    public void Configure(EntityTypeBuilder<OtpChallenge> challenge)
    {
        challenge.ToTable("OtpChallenges", "identity");
        challenge.HasKey(x => x.Id);
        challenge.Property(x => x.Id).ValueGeneratedNever();
        challenge.Property(x => x.PhoneNumberE164).HasMaxLength(13).IsRequired();
        challenge.Property(x => x.Purpose).HasMaxLength(OtpChallenge.MaximumPurposeLength).IsRequired();
        challenge.Property(x => x.CodeHash).HasColumnType("varbinary(32)").HasMaxLength(32).IsRequired();
        challenge.Property(x => x.CreatedAt).IsRequired();
        challenge.Property(x => x.ExpiresAt).IsRequired();
        challenge.Property(x => x.NextRequestAllowedAt).IsRequired();
        challenge.Property(x => x.Attempts).IsRequired();
        challenge.Property(x => x.Status).HasConversion<int>().IsRequired();
        challenge.HasIndex(x => new { x.PhoneNumberE164, x.Purpose, x.CreatedAt });
        challenge.HasIndex(x => new { x.Status, x.ExpiresAt });
        challenge.HasIndex(x => new { x.PhoneNumberE164, x.Purpose, x.NextRequestAllowedAt });
    }
}
