using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Creates and rotates administrator sessions with replay detection and family revocation.</summary>
public sealed class AdminSessionService(
    IAdminAccountRepository accountRepository,
    IAdminSessionRepository sessionRepository,
    ISecurityAuditRepository auditRepository,
    IAdminIdentityTransaction identityTransaction,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);
    private const int MaximumActiveSessions = 3;

    public Task<CreatedAdminSession?> CreateAsync(Guid adminAccountId, string? deviceLabel, CancellationToken cancellationToken) =>
        identityTransaction.ExecuteAsync(
            ct => CreateCoreAsync(adminAccountId, deviceLabel, ct),
            result => result is not null,
            cancellationToken);

    public Task<int> RevokeAllActiveAsync(Guid adminAccountId, Guid actorSessionId, CancellationToken cancellationToken) =>
        identityTransaction.ExecuteAsync(async ct =>
        {
            if (adminAccountId == Guid.Empty || actorSessionId == Guid.Empty)
                throw new ArgumentException("Administrator and actor session IDs are required.");

            var now = timeProvider.GetUtcNow();
            var revokedCount = await sessionRepository.RevokeAllActiveAsync(adminAccountId, now, ct);
            if (revokedCount > 0)
            {
                await auditRepository.AppendAsync(
                    SecurityAuditEvent.Create(now, "admin.session.logout_all", adminAccountId, actorSessionId, "success", "admin"),
                    ct);
            }

            return revokedCount;
        }, _ => true, cancellationToken);

    private async Task<CreatedAdminSession?> CreateCoreAsync(
        Guid adminAccountId, string? deviceLabel, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(adminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.Active) return null;

        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = AdminSession.Create(adminAccountId, HashToken(rawToken), now, now + RefreshTokenLifetime, deviceLabel);
        if (!await sessionRepository.AddWithinDeviceLimitAsync(session, MaximumActiveSessions, now, InactivityLimit, cancellationToken))
            return null;

        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.session.created", adminAccountId, session.Id, "success", "admin"),
            cancellationToken);
        return new CreatedAdminSession(session.Id, adminAccountId, rawToken, session.RefreshTokenExpiresAt);
    }

    public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(
        Guid adminAccountId, CancellationToken cancellationToken)
    {
        if (adminAccountId == Guid.Empty)
            throw new ArgumentException("Administrator ID is required.", nameof(adminAccountId));

        return sessionRepository.GetActiveSessionsAsync(
            adminAccountId, timeProvider.GetUtcNow(), InactivityLimit, cancellationToken);
    }

    public Task<RotatedAdminSession?> RotateAsync(string rawRefreshToken, CancellationToken cancellationToken) =>
        identityTransaction.ExecuteAsync(
            ct => RotateCoreAsync(rawRefreshToken, ct),
            _ => true,
            cancellationToken);

    private async Task<RotatedAdminSession?> RotateCoreAsync(string rawRefreshToken, CancellationToken cancellationToken)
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
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.session.refresh_reuse", consumed.AdminAccountId, consumed.SessionId, "detected", "admin"),
                cancellationToken);
            return null;
        }

        var account = await accountRepository.GetByIdAsync(session.AdminAccountId, cancellationToken);
        if (account is null || account.Status != AdminAccountStatus.Active)
        {
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.session.refresh_denied", session.AdminAccountId, session.Id, "denied", "admin"),
                cancellationToken);
            return null;
        }
        if (!session.IsUsable(now, InactivityLimit))
        {
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.session.refresh_denied", session.AdminAccountId, session.Id, "denied", "admin"),
                cancellationToken);
            return null;
        }

        var replacementToken = CreateOpaqueToken();
        var consumedToken = new ConsumedAdminRefreshToken(
            currentHash, session.Id, session.TokenFamilyId, session.AdminAccountId, now, session.RefreshTokenExpiresAt);
        session.RotateRefreshToken(currentHash, HashToken(replacementToken), now, InactivityLimit);
        if (!await sessionRepository.RotateWithHistoryAsync(session, consumedToken, cancellationToken))
        {
            await sessionRepository.RevokeTokenFamilyAsync(session.TokenFamilyId, now, cancellationToken);
            await auditRepository.AppendAsync(
                SecurityAuditEvent.Create(now, "admin.session.refresh_reuse", session.AdminAccountId, session.Id, "detected", "admin"),
                cancellationToken);
            return null;
        }

        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.session.refresh", session.AdminAccountId, session.Id, "success", "admin"),
            cancellationToken);
        return new RotatedAdminSession(session.Id, session.AdminAccountId, replacementToken, session.RefreshTokenExpiresAt);
    }

    public Task<bool> RevokeByRefreshTokenAsync(string rawRefreshToken, CancellationToken cancellationToken) =>
        identityTransaction.ExecuteAsync(
            ct => RevokeByRefreshTokenCoreAsync(rawRefreshToken, ct),
            _ => true,
            cancellationToken);

    private async Task<bool> RevokeByRefreshTokenCoreAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512) return false;
        var session = await sessionRepository.GetByRefreshTokenHashAsync(HashToken(rawRefreshToken), cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (session is null || !session.IsUsable(now, InactivityLimit)) return false;
        await sessionRepository.RevokeAsync(session.Id, now, cancellationToken);
        await auditRepository.AppendAsync(
            SecurityAuditEvent.Create(now, "admin.session.logout", session.AdminAccountId, session.Id, "success", "admin"),
            cancellationToken);
        return true;
    }

    private static string CreateOpaqueToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record CreatedAdminSession(Guid SessionId, Guid AdminAccountId, string RefreshToken, DateTimeOffset ExpiresAt)
{
    public IReadOnlyList<string>? RecoveryCodes { get; init; }
}
public sealed record RotatedAdminSession(Guid SessionId, Guid AdminAccountId, string RefreshToken, DateTimeOffset ExpiresAt);

public sealed record AdminSessionSummary(Guid SessionId, string? DeviceLabel, DateTimeOffset CreatedAt, DateTimeOffset LastActivityAt, DateTimeOffset ExpiresAt);
