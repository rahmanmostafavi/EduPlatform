using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public sealed class StudentSessionService(
    IStudentAccountRepository accountRepository,
    IStudentSessionRepository sessionRepository,
    ISecurityAuditRepository auditRepository,
    IStudentRefreshTokenRecoveryProtector recoveryProtector,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);
    private static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(2);
    private const int MaximumActiveSessions = 2;

    public async Task<CreatedStudentSession?> CreateAsync(Guid studentAccountId, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active) return null;
        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = StudentSession.Create(studentAccountId, HashToken(rawToken), now, now + RefreshTokenLifetime, deviceLabel);
        var audit = SecurityAuditEvent.Create(now, "session.created", studentAccountId, session.Id, "success", "student");
        if (!await sessionRepository.AddWithinDeviceLimitAndAuditAsync(
            session, audit, MaximumActiveSessions, now, InactivityLimit, cancellationToken)) return null;
        return new CreatedStudentSession(session.Id, studentAccountId, rawToken, session.RefreshTokenExpiresAt);
    }

    /// <summary>Creates a student session only when OTP verification and persistence can commit atomically.</summary>
    /// <remarks>The persistence transaction checks the device cap before consuming the purpose-bound OTP.</remarks>
    public async Task<CreatedStudentSession?> CreateAfterOtpVerificationAsync(
        Guid studentAccountId,
        string expectedPhoneNumberE164,
        string? deviceLabel,
        Func<CancellationToken, Task<bool>> verifyOtp,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            !string.Equals(account.PhoneNumberE164, expectedPhoneNumberE164, StringComparison.Ordinal))
            return null;

        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = StudentSession.Create(studentAccountId, HashToken(rawToken), now,
            now + RefreshTokenLifetime, deviceLabel);
        var audit = SecurityAuditEvent.Create(now, "session.created", studentAccountId,
            session.Id, "success", "student");

        if (!await sessionRepository.VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
            session, audit, expectedPhoneNumberE164, MaximumActiveSessions, now,
            InactivityLimit, verifyOtp, cancellationToken))
            return null;

        return new CreatedStudentSession(session.Id, studentAccountId, rawToken, session.RefreshTokenExpiresAt);
    }

    public async Task<RotatedStudentSession?> RotateAsync(string rawRefreshToken, Guid refreshRequestId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512 || refreshRequestId == Guid.Empty) return null;
        var currentHash = HashToken(rawRefreshToken);
        var session = await sessionRepository.GetByRefreshTokenHashAsync(currentHash, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (session is null)
        {
            var consumed = await sessionRepository.GetConsumedTokenByHashAsync(currentHash, cancellationToken);
            if (consumed is null) return null;
            if (consumed.RefreshRequestId == refreshRequestId)
                return await RecoverConsumedTokenAsync(consumed, refreshRequestId, now, cancellationToken);
            await RevokeReplayAsync(consumed, now, cancellationToken);
            return null;
        }

        var account = await accountRepository.GetByIdAsync(session.StudentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
        {
            await sessionRepository.RevokeTokenFamilyAndAuditAsync(session.TokenFamilyId, now,
                SecurityAuditEvent.Create(now, "session.refresh_denied", session.StudentAccountId, session.Id, "account_inactive", "student"), cancellationToken);
            return null;
        }
        if (!session.IsUsable(now, InactivityLimit))
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "session.refresh_denied", session.StudentAccountId, session.Id, "denied", "student"), cancellationToken);
            return null;
        }

        var replacementToken = CreateOpaqueToken();
        var recoveryExpiresAt = now + RecoveryWindow;
        var protectedToken = recoveryProtector.Protect(currentHash, session.Id, session.TokenFamilyId,
            session.StudentAccountId, refreshRequestId, recoveryExpiresAt, replacementToken);
        var consumedToken = new ConsumedStudentRefreshToken(
            currentHash, session.Id, session.TokenFamilyId, session.StudentAccountId, now, session.RefreshTokenExpiresAt,
            refreshRequestId, protectedToken.Ciphertext, protectedToken.Nonce, protectedToken.Tag,
            protectedToken.KeyId, recoveryExpiresAt);
        session.RotateRefreshToken(currentHash, HashToken(replacementToken), now, InactivityLimit, RefreshTokenLifetime);
        var audit = SecurityAuditEvent.Create(now, "session.refresh", session.StudentAccountId, session.Id, "success", "student");

        if (!await sessionRepository.RotateWithHistoryAndAuditAsync(session, consumedToken, audit, cancellationToken))
        {
            var raced = await sessionRepository.GetConsumedTokenByHashAsync(currentHash, cancellationToken);
            if (raced?.RefreshRequestId == refreshRequestId)
                return await RecoverConsumedTokenAsync(raced, refreshRequestId, timeProvider.GetUtcNow(), cancellationToken);
            if (raced is not null) await RevokeReplayAsync(raced, timeProvider.GetUtcNow(), cancellationToken);
            return null;
        }
        return new RotatedStudentSession(session.Id, session.StudentAccountId, replacementToken, session.RefreshTokenExpiresAt);
    }

    private async Task<RotatedStudentSession?> RecoverConsumedTokenAsync(
        ConsumedStudentRefreshToken consumed, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (consumed.RefreshRequestId != requestId ||
            consumed.RecoveryExpiresAt is not { } expiresAt || expiresAt <= now ||
            consumed.RecoveryCiphertext is null || consumed.RecoveryNonce is null ||
            consumed.RecoveryTag is null || string.IsNullOrWhiteSpace(consumed.RecoveryKeyId))
            return await DenyRecoveryAsync(consumed, now, "recovery_expired_or_unavailable", cancellationToken);

        var session = await sessionRepository.GetByIdAsync(consumed.SessionId, cancellationToken);
        if (session is null || session.TokenFamilyId != consumed.TokenFamilyId ||
            session.StudentAccountId != consumed.StudentAccountId || !session.IsUsable(now, InactivityLimit))
            return await DenyRecoveryAsync(consumed, now, "session_unusable", cancellationToken);
        var account = await accountRepository.GetByIdAsync(consumed.StudentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
            return await DenyRecoveryAsync(consumed, now, "account_inactive", cancellationToken);

        string token;
        try
        {
            token = recoveryProtector.Unprotect(consumed.RecoveryKeyId, consumed.TokenHash,
                consumed.SessionId, consumed.TokenFamilyId, consumed.StudentAccountId, requestId,
                expiresAt, consumed.RecoveryCiphertext, consumed.RecoveryNonce, consumed.RecoveryTag);
        }
        catch (CryptographicException)
        {
            await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.refresh_recovery_denied",
                consumed.StudentAccountId, consumed.SessionId, "decryption_failed", "student"), cancellationToken);
            return null;
        }

        var recoveredHash = Convert.FromHexString(HashToken(token));
        var activeHash = Convert.FromHexString(session.RefreshTokenHash);
        if (!CryptographicOperations.FixedTimeEquals(recoveredHash, activeHash))
            return await DenyRecoveryAsync(consumed, now, "replacement_token_mismatch", cancellationToken);
        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.refresh_recovered",
            consumed.StudentAccountId, consumed.SessionId, "success", "student"), cancellationToken);
        return new RotatedStudentSession(session.Id, session.StudentAccountId, token, session.RefreshTokenExpiresAt);
    }


    private async Task<RotatedStudentSession?> DenyRecoveryAsync(
        ConsumedStudentRefreshToken consumed, DateTimeOffset now, string outcome, CancellationToken cancellationToken)
    {
        await auditRepository.AppendAsync(SecurityAuditEvent.Create(now, "session.refresh_recovery_denied",
            consumed.StudentAccountId, consumed.SessionId, outcome, "student"), cancellationToken);
        return null;
    }

    private Task RevokeReplayAsync(ConsumedStudentRefreshToken consumed, DateTimeOffset now, CancellationToken cancellationToken) =>
        sessionRepository.RevokeTokenFamilyAndAuditAsync(consumed.TokenFamilyId, now,
            SecurityAuditEvent.Create(now, "session.refresh_reuse", consumed.StudentAccountId, consumed.SessionId, "detected", "student"),
            cancellationToken);

    public async Task<bool> RevokeByRefreshTokenAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512) return false;
        var session = await sessionRepository.GetByRefreshTokenHashAsync(HashToken(rawRefreshToken), cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (session is null || !session.IsUsable(now, InactivityLimit)) return false;
        await sessionRepository.RevokeAndAuditAsync(session.Id, now,
            SecurityAuditEvent.Create(now, "session.logout", session.StudentAccountId, session.Id, "success", "student"), cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<ActiveStudentSession>> ListActiveSessionsAsync(Guid studentAccountId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
            return [];

        var now = timeProvider.GetUtcNow();
        var sessions = await sessionRepository.ListActiveForAccountAsync(
            studentAccountId, now, InactivityLimit, cancellationToken);
        return sessions
            .OrderByDescending(x => x.LastActivityAt)
            .Select(x => new ActiveStudentSession(
                x.Id, x.DeviceLabel, x.CreatedAt, x.LastActivityAt,
                x.RefreshTokenExpiresAt, x.Id == currentSessionId))
            .ToArray();
    }

    public async Task<int> RevokeAllSessionsAsync(Guid studentAccountId, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
            return 0;

        var now = timeProvider.GetUtcNow();
        return await sessionRepository.RevokeAllForAccountAndAuditAsync(
            studentAccountId, now,
            SecurityAuditEvent.Create(now, "session.logout_all", studentAccountId, null, "success", "student"),
            cancellationToken);
    }

    public async Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await sessionRepository.RevokeAndAuditAsync(sessionId, now,
            SecurityAuditEvent.Create(now, "session.revoked", null, sessionId, "success", "system"), cancellationToken);
    }

    private static string CreateOpaqueToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record CreatedStudentSession(Guid SessionId, Guid AccountId, string RefreshToken, DateTimeOffset ExpiresAt);
public sealed record RotatedStudentSession(Guid SessionId, Guid StudentAccountId, string RefreshToken, DateTimeOffset ExpiresAt);
public sealed record ActiveStudentSession(Guid SessionId, string? DeviceLabel, DateTimeOffset CreatedAt, DateTimeOffset LastActivityAt, DateTimeOffset RefreshTokenExpiresAt, bool IsCurrent);
