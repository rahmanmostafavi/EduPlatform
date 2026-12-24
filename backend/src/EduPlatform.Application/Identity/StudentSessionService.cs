using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>
/// Creates and rotates opaque refresh tokens. Access-token issuance is intentionally
/// delegated to the API layer until its signing configuration is established.
/// </summary>
public sealed class StudentSessionService(
    IStudentAccountRepository accountRepository,
    IStudentSessionRepository sessionRepository,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);
    private const int MaximumActiveSessions = 2;

    public async Task<CreatedStudentSession?> CreateAsync(
        Guid studentAccountId,
        string? deviceLabel,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var rawToken = CreateOpaqueToken();
        var session = StudentSession.Create(
            studentAccountId,
            HashToken(rawToken),
            now,
            now + RefreshTokenLifetime,
            deviceLabel);

        var added = await sessionRepository.AddWithinDeviceLimitAsync(
            session,
            MaximumActiveSessions,
            now,
            InactivityLimit,
            cancellationToken);

        return added ? new CreatedStudentSession(session.Id, studentAccountId, rawToken, session.RefreshTokenExpiresAt) : null;
    }

    public async Task<RotatedStudentSession?> RotateAsync(
        string rawRefreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512)
        {
            return null;
        }

        var currentHash = HashToken(rawRefreshToken);
        var session = await sessionRepository.GetByRefreshTokenHashAsync(currentHash, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (!session.IsUsable(now, InactivityLimit))
        {
            return null;
        }

        var replacementToken = CreateOpaqueToken();
        session.RotateRefreshToken(currentHash, HashToken(replacementToken), now, InactivityLimit);
        if (!await sessionRepository.UpdateAsync(session, cancellationToken))
            return null;

        return new RotatedStudentSession(session.Id, session.StudentAccountId, replacementToken, session.RefreshTokenExpiresAt);
    }

    public async Task<bool> RevokeByRefreshTokenAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken) || rawRefreshToken.Length > 512)
            return false;

        var session = await sessionRepository.GetByRefreshTokenHashAsync(HashToken(rawRefreshToken), cancellationToken);
        if (session is null || !session.IsUsable(timeProvider.GetUtcNow(), InactivityLimit))
            return false;

        await sessionRepository.RevokeAsync(session.Id, timeProvider.GetUtcNow(), cancellationToken);
        return true;
    }

    public Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken) =>
        sessionRepository.RevokeAsync(sessionId, timeProvider.GetUtcNow(), cancellationToken);

    private static string CreateOpaqueToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record CreatedStudentSession(
    Guid SessionId,
    Guid AccountId,
    string RefreshToken,
    DateTimeOffset ExpiresAt);

public sealed record RotatedStudentSession(
    Guid SessionId,
    Guid StudentAccountId,
    string RefreshToken,
    DateTimeOffset ExpiresAt);
