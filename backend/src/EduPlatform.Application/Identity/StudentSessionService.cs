using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public sealed class StudentSessionService(
    IStudentAccountRepository accountRepository,
    IStudentSessionRepository sessionRepository,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);
    private const int MaximumActiveSessions = 2;

    public async Task<CreatedStudentSession?> CreateAsync(Guid studentAccountId, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active) return null;

        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = StudentSession.Create(studentAccountId, HashToken(rawToken), now, now + RefreshTokenLifetime, deviceLabel);
        var added = await sessionRepository.AddWithinDeviceLimitAsync(session, MaximumActiveSessions, now, InactivityLimit, cancellationToken);
        if (!added) return null;

        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.created", studentAccountId, session.Id, "success", "student"), cancellationToken);
        return new CreatedStudentSession(session.Id, studentAccountId, rawToken, session.RefreshTokenExpiresAt);
    }

    public async Task<RotatedStudentSession?> RotateAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512) return null;
        var currentHash = HashToken(rawRefreshToken);
        var session = await sessionRepository.GetByRefreshTokenHashAsync(currentHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (session is null)
        {
            var consumed = await sessionRepository.GetConsumedTokenByHashAsync(currentHash, cancellationToken);
            if (consumed is null) return null;

            await sessionRepository.RevokeTokenFamilyAsync(consumed.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.refresh_reuse", consumed.StudentAccountId, consumed.SessionId, "detected", "student"), cancellationToken);
            return null;
        }
        var account = await accountRepository.GetByIdAsync(session.StudentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
        {
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "session.refresh_denied", session.StudentAccountId, session.Id, "account_inactive", "student"),
                cancellationToken);
            return null;
        }

        if (!session.IsUsable(now, InactivityLimit))
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "session.refresh_denied", session.StudentAccountId, session.Id, "denied", "student"),
                cancellationToken);
            return null;
        }

        var replacementToken = CreateOpaqueToken();
        var consumedToken = new ConsumedStudentRefreshToken(
            currentHash, session.Id, session.TokenFamilyId, session.StudentAccountId, now, session.RefreshTokenExpiresAt);
        session.RotateRefreshToken(currentHash, HashToken(replacementToken), now, InactivityLimit, RefreshTokenLifetime);
        if (!await sessionRepository.RotateWithHistoryAsync(session, consumedToken, cancellationToken))
        {
            // A concurrent request already consumed this one-time token. Revoke the family
            // so a race cannot leave a potentially compromised session active.
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "session.refresh_reuse", session.StudentAccountId, session.Id, "detected", "student"),
                cancellationToken);
            return null;
        }

        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.refresh", session.StudentAccountId, session.Id, "success", "student"), cancellationToken);
        return new RotatedStudentSession(session.Id, session.StudentAccountId, replacementToken, session.RefreshTokenExpiresAt);
    }

    public async Task<bool> RevokeByRefreshTokenAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512) return false;
        var session = await sessionRepository.GetByRefreshTokenHashAsync(HashToken(rawRefreshToken), cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (session is null || !session.IsUsable(now, InactivityLimit)) return false;

        await sessionRepository.RevokeAsync(session.Id, now, cancellationToken);
        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.logout", session.StudentAccountId, session.Id, "success", "student"), cancellationToken);
        return true;
    }

    public async Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await sessionRepository.RevokeAsync(sessionId, now, cancellationToken);
        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.revoked", null, sessionId, "success", "system"), cancellationToken);
    }

    private static string CreateOpaqueToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record CreatedStudentSession(Guid SessionId, Guid AccountId, string RefreshToken, DateTimeOffset ExpiresAt);
public sealed record RotatedStudentSession(Guid SessionId, Guid StudentAccountId, string RefreshToken, DateTimeOffset ExpiresAt);
