using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class ConsumedStudentRefreshTokenConfiguration : IEntityTypeConfiguration<ConsumedStudentRefreshToken>
{
    public void Configure(EntityTypeBuilder<ConsumedStudentRefreshToken> token)
    {
        token.ToTable("ConsumedStudentRefreshTokens", "identity");
        token.HasKey(x => x.TokenHash);
        token.Property(x => x.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired();
        token.Property(x => x.SessionId).IsRequired();
        token.Property(x => x.TokenFamilyId).IsRequired();
        token.Property(x => x.StudentAccountId).IsRequired();
        token.Property(x => x.ConsumedAt).IsRequired();
        token.Property(x => x.ExpiresAt).IsRequired();
        token.HasIndex(x => x.TokenFamilyId);
        token.HasIndex(x => x.ExpiresAt);
        token.Property(x => x.RefreshRequestId).IsRequired(false);
        token.HasIndex(x => x.RefreshRequestId).IsUnique().HasFilter("[RefreshRequestId] IS NOT NULL");
        token.Property(x => x.RecoveryCiphertext).HasColumnType("varbinary(max)").IsRequired(false);
        token.Property(x => x.RecoveryNonce).HasColumnType("varbinary(12)").HasMaxLength(12).IsRequired(false);
        token.Property(x => x.RecoveryTag).HasColumnType("varbinary(16)").HasMaxLength(16).IsRequired(false);
        token.Property(x => x.RecoveryKeyId).HasMaxLength(100).IsRequired(false);
        token.Property(x => x.RecoveryExpiresAt).IsRequired(false);
        token.HasIndex(x => x.RecoveryExpiresAt).HasFilter("[RecoveryExpiresAt] IS NOT NULL");
    }
}