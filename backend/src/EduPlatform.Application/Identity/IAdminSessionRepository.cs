using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public interface IAdminSessionRepository
{
    Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<bool> AddWithinDeviceLimitAsync(AdminSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken);
    Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
    Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
    Task<bool> RotateWithHistoryAsync(AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken);
    Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
}
