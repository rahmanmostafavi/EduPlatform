using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>SQL-backed administrator session repository with atomic token-history writes.</summary>
public sealed class AdminSessionRepository(EduPlatformDbContext dbContext) : IAdminSessionRepository
{
    public async Task<bool> AddWithinDeviceLimitAsync(
        AdminSession session, int maximumActiveSessions, DateTimeOffset now,
        TimeSpan inactivityLimit, CancellationToken cancellationToken)
    {
        if (maximumActiveSessions <= 0) throw new ArgumentOutOfRangeException(nameof(maximumActiveSessions));
        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        var inactivityCutoff = now - inactivityLimit;
        var activeCount = await dbContext.AdminSessions
            .Where(x => x.AdminAccountId == session.AdminAccountId && x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now && x.LastActivityAt > inactivityCutoff)
            .CountAsync(cancellationToken);

        if (activeCount >= maximumActiveSessions)
        {
            if (ownsTransaction) await transaction!.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.AdminSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (ownsTransaction) await transaction!.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(
        Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
    {
        return await dbContext.AdminSessions
            .AsNoTracking()
            .Where(x => x.AdminAccountId == adminAccountId &&
                        x.RevokedAt == null &&
                        x.RefreshTokenExpiresAt > now &&
                        x.LastActivityAt > now - inactivityLimit)
            .OrderByDescending(x => x.LastActivityAt)
            .Select(x => new AdminSessionSummary(
                x.Id, x.DeviceLabel, x.CreatedAt, x.LastActivityAt, x.RefreshTokenExpiresAt))
            .ToListAsync(cancellationToken);
    }

    public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
        dbContext.AdminSessions.SingleOrDefaultAsync(x => x.RefreshTokenHash == refreshTokenHash, cancellationToken);

    public async Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var session = await dbContext.AdminSessions.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);
        if (session is null) return;
        session.Revoke(revokedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
        dbContext.AdminSessions
            .Where(x => x.AdminAccountId == adminAccountId && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, revokedAt), cancellationToken);

    public async Task<bool> RotateWithHistoryAsync(AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken)
    {
        dbContext.ConsumedAdminRefreshTokens.Add(consumedToken);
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
            DetachFailedRotation(session, consumedToken);
            return false;
        }
        catch (DbUpdateException)
        {
            DetachFailedRotation(session, consumedToken);
            throw;
        }
    }

    public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.ConsumedAdminRefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.AdminSessions
            .Where(x => x.TokenFamilyId == tokenFamilyId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(revokedAt);
        if (sessions.Count > 0) await dbContext.SaveChangesAsync(cancellationToken);
    }

    private void DetachFailedRotation(AdminSession session, ConsumedAdminRefreshToken consumedToken)
    {
        dbContext.Entry(consumedToken).State = EntityState.Detached;
        dbContext.Entry(session).State = EntityState.Detached;
    }
}
