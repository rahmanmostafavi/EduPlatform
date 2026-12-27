using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Creates, rotates, and revokes persistent sessions for teacher identities only.</summary>
public sealed class TeacherSessionService(
    ITeacherAccountRepository accountRepository,
    ITeacherSessionRepository sessionRepository,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider,
    IIdentityTransaction? identityTransaction = null)
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);
    private const int MaximumActiveSessions = 3;

    public Task<CreatedTeacherSession?> CreateAsync(Guid teacherAccountId, string? deviceLabel, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => CreateCoreAsync(teacherAccountId, deviceLabel, ct), result => result is not null, cancellationToken);

    private async Task<CreatedTeacherSession?> CreateCoreAsync(Guid teacherAccountId, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(teacherAccountId, cancellationToken);
        if (account is null || account.Status != TeacherAccountStatus.Active) return null;

        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = TeacherSession.Create(teacherAccountId, HashToken(rawToken), now, now + RefreshTokenLifetime, deviceLabel);
        if (!await sessionRepository.AddWithinDeviceLimitAsync(session, MaximumActiveSessions, now, InactivityLimit, cancellationToken))
            return null;

        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.created", teacherAccountId, session.Id, "success", "teacher"), cancellationToken);
        return new CreatedTeacherSession(session.Id, teacherAccountId, rawToken, session.RefreshTokenExpiresAt);
    }

    public Task<RotatedTeacherSession?> RotateAsync(string rawRefreshToken, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => RotateCoreAsync(rawRefreshToken, ct), _ => true, cancellationToken);

    private async Task<RotatedTeacherSession?> RotateCoreAsync(string rawRefreshToken, CancellationToken cancellationToken)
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
            await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.refresh_reuse", consumed.TeacherAccountId, consumed.SessionId, "detected", "teacher"), cancellationToken);
            return null;
        }

        var account = await accountRepository.GetByIdAsync(session.TeacherAccountId, cancellationToken);
        if (account is null || account.Status != TeacherAccountStatus.Active)
        {
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.refresh", session.TeacherAccountId, session.Id, "account_inactive", "teacher"), cancellationToken);
            return null;
        }

        if (!session.IsUsable(now, InactivityLimit)) return null;
        var replacementToken = CreateOpaqueToken();
        var consumedToken = new ConsumedTeacherRefreshToken(
            currentHash, session.Id, session.TokenFamilyId, session.TeacherAccountId, now, session.RefreshTokenExpiresAt);
        session.RotateRefreshToken(currentHash, HashToken(replacementToken), now, InactivityLimit);

        if (!await sessionRepository.RotateWithHistoryAsync(session, consumedToken, cancellationToken))
        {
            // A concurrent request won the one-time token rotation. Treat the losing use as replay
            // and revoke every session in the token family rather than leaving a potentially stolen
            // session active.
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.refresh_reuse", session.TeacherAccountId, session.Id, "detected", "teacher"), cancellationToken);
            return null;
        }

        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.refresh", session.TeacherAccountId, session.Id, "success", "teacher"), cancellationToken);
        return new RotatedTeacherSession(session.Id, session.TeacherAccountId, replacementToken, session.RefreshTokenExpiresAt);
    }

    public Task<bool> RevokeByRefreshTokenAsync(string rawRefreshToken, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => RevokeByRefreshTokenCoreAsync(rawRefreshToken, ct), result => result, cancellationToken);

    private async Task<bool> RevokeByRefreshTokenCoreAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512) return false;
        var session = await sessionRepository.GetByRefreshTokenHashAsync(HashToken(rawRefreshToken), cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (session is null || !session.IsUsable(now, InactivityLimit)) return false;

        await sessionRepository.RevokeAsync(session.Id, now, cancellationToken);
        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "teacher.session.logout", session.TeacherAccountId, session.Id, "success", "teacher"), cancellationToken);
        return true;
    }

    private Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken cancellationToken) =>
        identityTransaction is null ? operation(cancellationToken) : identityTransaction.ExecuteAsync(operation, shouldCommit, cancellationToken);

    private static string CreateOpaqueToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record CreatedTeacherSession(Guid SessionId, Guid TeacherAccountId, string RefreshToken, DateTimeOffset ExpiresAt);
public sealed record RotatedTeacherSession(Guid SessionId, Guid TeacherAccountId, string RefreshToken, DateTimeOffset ExpiresAt);
