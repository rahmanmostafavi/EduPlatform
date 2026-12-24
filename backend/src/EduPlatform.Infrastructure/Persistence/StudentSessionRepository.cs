using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>SQL-backed session repository with serializable device-limit enforcement.</summary>
public sealed class StudentSessionRepository(EduPlatformDbContext dbContext) : IStudentSessionRepository
{
    public async Task<bool> AddWithinDeviceLimitAsync(
        StudentSession session,
        int maximumActiveSessions,
        DateTimeOffset now,
        TimeSpan inactivityLimit,
        CancellationToken cancellationToken)
    {
        if (maximumActiveSessions <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumActiveSessions));
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var activeCount = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == session.StudentAccountId)
            .Where(x => x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now)
            .Where(x => x.LastActivityAt + inactivityLimit > now)
            .CountAsync(cancellationToken);

        if (activeCount >= maximumActiveSessions)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.StudentSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<StudentSession?> GetByRefreshTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken) =>
        dbContext.StudentSessions.SingleOrDefaultAsync(
            x => x.RefreshTokenHash == refreshTokenHash,
            cancellationToken);

    public async Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var session = await dbContext.StudentSessions.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);
        if (session is null) return;

        session.Revoke(revokedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsync(StudentSession session, CancellationToken cancellationToken)
    {
        try
        {
            // The entity is already tracked from the refresh-token lookup.
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
