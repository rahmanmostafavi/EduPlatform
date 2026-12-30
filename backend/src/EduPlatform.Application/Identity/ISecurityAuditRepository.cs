using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Append-only port for security-relevant events.</summary>
public interface ISecurityAuditRepository
{
    Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
}
