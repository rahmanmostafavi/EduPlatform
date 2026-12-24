using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class SecurityAuditEventConfiguration : IEntityTypeConfiguration<SecurityAuditEvent>
{
    public void Configure(EntityTypeBuilder<SecurityAuditEvent> audit)
    {
        audit.ToTable("SecurityAuditEvents", "identity");
        audit.HasKey(x => x.Id);
        audit.Property(x => x.Id).ValueGeneratedNever();
        audit.Property(x => x.OccurredAt).IsRequired();
        audit.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        audit.Property(x => x.AccountId);
        audit.Property(x => x.SessionId);
        audit.Property(x => x.Outcome).HasMaxLength(40).IsRequired();
        audit.Property(x => x.Source).HasMaxLength(80);
        audit.HasIndex(x => new { x.AccountId, x.OccurredAt });
        audit.HasIndex(x => new { x.EventType, x.OccurredAt });
    }
}
