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
    }
}