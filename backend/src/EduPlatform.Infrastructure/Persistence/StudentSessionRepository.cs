using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Data.SqlClient;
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

        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;

        var activeCount = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == session.StudentAccountId)
            .Where(x => x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now)
            .Where(x => x.LastActivityAt + inactivityLimit > now)
            .CountAsync(cancellationToken);

        if (activeCount >= maximumActiveSessions)
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.StudentSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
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

    public async Task<bool> RotateWithHistoryAsync(StudentSession session, ConsumedStudentRefreshToken consumedToken, CancellationToken cancellationToken)
    {
        dbContext.ConsumedStudentRefreshTokens.Add(consumedToken);
        try
        {
            // EF Core wraps the concurrency-checked session update and history insert in one transaction.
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
            // Another request already inserted this one-time refresh-token hash.
            DetachFailedRotation(session, consumedToken);
            return false;
        }
        catch (DbUpdateException)
        {
            DetachFailedRotation(session, consumedToken);
            throw;
        }
    }

    private void DetachFailedRotation(StudentSession session, ConsumedStudentRefreshToken consumedToken)
    {
        dbContext.Entry(consumedToken).State = EntityState.Detached;
        dbContext.Entry(session).State = EntityState.Detached;
    }

    public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.ConsumedStudentRefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.StudentSessions
            .Where(x => x.TokenFamilyId == tokenFamilyId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(revokedAt);
        if (sessions.Count > 0) await dbContext.SaveChangesAsync(cancellationToken);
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
