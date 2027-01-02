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
        audit.Property(x => x.Operation).HasMaxLength(80);
        audit.Property(x => x.ResourceType).HasMaxLength(80);
        audit.Property(x => x.Reason).HasMaxLength(300);
        audit.Property(x => x.ActorAdminAccountId);
        audit.Property(x => x.ActorSessionId);
        audit.Property(x => x.TargetAdminAccountId);
        audit.Property(x => x.TargetRoleId);
        audit.Property(x => x.ResourceId);
        audit.Property(x => x.CorrelationId);
        audit.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.ActorAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<AdminAccount>().WithMany().HasForeignKey(x => x.TargetAdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<AdminSession>().WithMany().HasForeignKey(x => x.ActorSessionId)
            .OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<AdminRole>().WithMany().HasForeignKey(x => x.TargetRoleId)
            .OnDelete(DeleteBehavior.Restrict);
        audit.HasIndex(x => new { x.AccountId, x.OccurredAt });
        audit.HasIndex(x => new { x.EventType, x.OccurredAt });
        audit.HasIndex(x => new { x.ActorAdminAccountId, x.OccurredAt });
        audit.HasIndex(x => new { x.TargetAdminAccountId, x.OccurredAt });
        audit.HasIndex(x => new { x.TargetRoleId, x.OccurredAt });
        audit.HasIndex(x => x.CorrelationId);
    }
}
