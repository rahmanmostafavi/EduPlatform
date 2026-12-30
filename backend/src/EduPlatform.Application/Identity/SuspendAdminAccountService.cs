using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>
/// Coordinates administrator suspension, session revocation, and audit persistence.
/// The invoking application boundary must authorize the actor for account suspension before calling this service.
/// </summary>
public sealed class SuspendAdminAccountService(
    IAdminAccountRepository accountRepository,
    IAdminSessionRepository sessionRepository,
    ISecurityAuditRepository auditRepository,
    IAdminIdentityTransaction identityTransaction,
    AdminAuthorizationService authorizationService,
    TimeProvider timeProvider)
{
    public Task<bool> ExecuteAsync(
        Guid actorAdminAccountId,
        Guid actorSessionId,
        Guid targetAdminAccountId,
        string reason,
        CancellationToken cancellationToken) =>
        identityTransaction.ExecuteAsync(async ct =>
        {
            if (actorAdminAccountId == Guid.Empty)
                throw new ArgumentException("Actor administrator ID is required.", nameof(actorAdminAccountId));
            if (actorSessionId == Guid.Empty)
                throw new ArgumentException("Actor session ID is required.", nameof(actorSessionId));
            if (targetAdminAccountId == Guid.Empty)
                throw new ArgumentException("Target administrator ID is required.", nameof(targetAdminAccountId));
            if (actorAdminAccountId == targetAdminAccountId)
                throw new ArgumentException("An administrator cannot suspend their own account.", nameof(targetAdminAccountId));
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);
            reason = reason.Trim();
            if (reason.Length > 300)
                throw new ArgumentOutOfRangeException(nameof(reason), "Suspension reason cannot exceed 300 characters.");

            var actor = await accountRepository.GetByIdAsync(actorAdminAccountId, ct);
            if (actor is null || actor.Status != AdminAccountStatus.Active ||
                !await authorizationService.IsSessionActiveAsync(actorAdminAccountId, actorSessionId, ct))
                throw new UnauthorizedAccessException("The acting administrator session is not active.");

            var target = await accountRepository.GetByIdAsync(targetAdminAccountId, ct);
            if (target is null) return false;
            if (target.Status == AdminAccountStatus.Disabled)
                throw new InvalidOperationException("A disabled administrator cannot be suspended.");
            if (target.Status == AdminAccountStatus.Suspended)
                return false;

            var now = timeProvider.GetUtcNow();
            target.Suspend(now);
            await accountRepository.SaveChangesAsync(ct);
            await sessionRepository.RevokeAllActiveAsync(targetAdminAccountId, now, ct);
            await auditRepository.AppendAsync(
                SecurityAuditEvent.CreateAdminAccountSuspension(
                    now, actorAdminAccountId, actorSessionId, targetAdminAccountId, reason), ct);
            return true;
        }, changed => changed, cancellationToken);
}
