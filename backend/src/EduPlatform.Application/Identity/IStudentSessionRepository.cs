using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persistence port for server-side student sessions.</summary>
public interface IStudentSessionRepository
{
    Task<bool> AddWithinDeviceLimitAsync(
        StudentSession session,
        int maximumActiveSessions,
        DateTimeOffset now,
        TimeSpan inactivityLimit,
        CancellationToken cancellationToken);

    Task<StudentSession?> GetByRefreshTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken);

    Task UpdateAsync(StudentSession session, CancellationToken cancellationToken);
}
