using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>SQL-backed teacher session repository with atomic token-history writes.</summary>
public sealed class TeacherSessionRepository(EduPlatformDbContext dbContext) : ITeacherSessionRepository
{
    public async Task<bool> AddWithinDeviceLimitAsync(
        TeacherSession session,
        int maximumActiveSessions,
        DateTimeOffset now,
        TimeSpan inactivityLimit,
        CancellationToken cancellationToken)
    {
        if (maximumActiveSessions <= 0) throw new ArgumentOutOfRangeException(nameof(maximumActiveSessions));

        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        var activeCount = await dbContext.TeacherSessions
            .Where(x => x.TeacherAccountId == session.TeacherAccountId && x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now && x.LastActivityAt + inactivityLimit > now)
            .CountAsync(cancellationToken);

        if (activeCount >= maximumActiveSessions)
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.TeacherSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<TeacherSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
        dbContext.TeacherSessions.SingleOrDefaultAsync(x => x.RefreshTokenHash == refreshTokenHash, cancellationToken);

    public async Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var session = await dbContext.TeacherSessions.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);
        if (session is null) return;
        session.Revoke(revokedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RotateWithHistoryAsync(TeacherSession session, ConsumedTeacherRefreshToken consumedToken, CancellationToken cancellationToken)
    {
        dbContext.ConsumedTeacherRefreshTokens.Add(consumedToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            DetachFailedRotation(session, consumedToken);
            return false;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            // A concurrent request already consumed this refresh-token hash.
            DetachFailedRotation(session, consumedToken);
            return false;
        }
        catch (DbUpdateException)
        {
            DetachFailedRotation(session, consumedToken);
            throw;
        }
    }

    public Task<ConsumedTeacherRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.ConsumedTeacherRefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.TeacherSessions
            .Where(x => x.TokenFamilyId == tokenFamilyId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(revokedAt);
        if (sessions.Count > 0) await dbContext.SaveChangesAsync(cancellationToken);
    }

    private void DetachFailedRotation(TeacherSession session, ConsumedTeacherRefreshToken consumedToken)
    {
        dbContext.Entry(consumedToken).State = EntityState.Detached;
        dbContext.Entry(session).State = EntityState.Detached;
    }
}
