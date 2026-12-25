using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persistence port for independent teacher refresh-token sessions.</summary>
public interface ITeacherSessionRepository
{
    Task<bool> AddWithinDeviceLimitAsync(TeacherSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<TeacherSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken);
    Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
    Task<bool> RotateWithHistoryAsync(TeacherSession session, ConsumedTeacherRefreshToken consumedToken, CancellationToken cancellationToken);
    Task<ConsumedTeacherRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
}
