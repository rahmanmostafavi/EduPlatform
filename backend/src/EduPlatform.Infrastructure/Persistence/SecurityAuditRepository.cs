using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>Persists append-only security audit events.</summary>
public sealed class SecurityAuditRepository(EduPlatformDbContext dbContext) : ISecurityAuditRepository
{
    public async Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        dbContext.SecurityAuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
