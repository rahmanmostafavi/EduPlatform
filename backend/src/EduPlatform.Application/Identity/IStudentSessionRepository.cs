using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persistence port for server-side student sessions.</summary>
public interface IStudentSessionRepository
{
    Task<bool> AddWithinDeviceLimitAndAuditAsync(StudentSession session, SecurityAuditEvent auditEvent, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(StudentSession session, SecurityAuditEvent auditEvent, string expectedPhoneNumberE164, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, Func<CancellationToken, Task<bool>> verifyOtp, CancellationToken cancellationToken);
    Task<StudentSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken);
    Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken);
    Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
    Task<bool> UpdateAsync(StudentSession session, CancellationToken cancellationToken);
    Task<bool> RotateWithHistoryAndAuditAsync(StudentSession session, ConsumedStudentRefreshToken consumedToken, SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
    Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task RevokeTokenFamilyAndAuditAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
    Task<bool> IsActiveAsync(Guid studentAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(Guid studentAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);
    Task<int> RevokeAllForAccountAndAuditAsync(Guid studentAccountId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
}
