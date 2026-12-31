using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>SQL-backed session repository with serializable device-limit enforcement.</summary>
public sealed class StudentSessionRepository(EduPlatformDbContext dbContext) : IStudentSessionRepository
{
    public async Task<bool> AddWithinDeviceLimitAndAuditAsync(
        StudentSession session,
        SecurityAuditEvent auditEvent,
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
            .Where(x => x.LastActivityAt > now - inactivityLimit)
            .CountAsync(cancellationToken);

        if (activeCount >= maximumActiveSessions)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.StudentSessions.Add(session);
        dbContext.SecurityAuditEvents.Add(auditEvent);
        try
        {
            // Session creation and its security audit record commit as one unit.
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            dbContext.Entry(session).State = EntityState.Detached;
            dbContext.Entry(auditEvent).State = EntityState.Detached;
            throw;
        }
    }

    public async Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
        StudentSession session,
        SecurityAuditEvent auditEvent,
        string expectedPhoneNumberE164,
        int maximumActiveSessions,
        DateTimeOffset now,
        TimeSpan inactivityLimit,
        Func<CancellationToken, Task<bool>> verifyOtp,
        CancellationToken cancellationToken)
    {
        if (maximumActiveSessions <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumActiveSessions));
        ArgumentNullException.ThrowIfNull(verifyOtp);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        // Re-check account state and phone under the same transaction as OTP consumption.
        var accountIsValid = await dbContext.StudentAccounts.AnyAsync(
            x => x.Id == session.StudentAccountId &&
                 x.PhoneNumberE164 == expectedPhoneNumberE164 &&
                 x.Status == StudentAccountStatus.Active,
            cancellationToken);
        if (!accountIsValid)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // Serializable range protection prevents concurrent sign-ins from exceeding the device cap.
        var activeCount = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == session.StudentAccountId)
            .Where(x => x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now)
            .Where(x => x.LastActivityAt > now - inactivityLimit)
            .CountAsync(cancellationToken);
        if (activeCount >= maximumActiveSessions)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // SqlOneTimePasswordService detects this ambient transaction and does not commit it independently.
        // Commit a failed verification so attempt counters/expiry state persist, without creating a session.
        if (!await verifyOtp(cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        dbContext.StudentSessions.Add(session);
        dbContext.SecurityAuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(
        Guid studentAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
        await dbContext.StudentSessions.AsNoTracking()
            .Where(x => x.StudentAccountId == studentAccountId)
            .Where(x => x.RevokedAt == null)
            .Where(x => x.RefreshTokenExpiresAt > now)
            .Where(x => x.LastActivityAt > now - inactivityLimit)
            .OrderByDescending(x => x.LastActivityAt)
            .ToListAsync(cancellationToken);

    public async Task<int> RevokeAllForAccountAndAuditAsync(
        Guid studentAccountId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var sessions = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == studentAccountId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
            session.Revoke(revokedAt);

        dbContext.SecurityAuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return sessions.Count;
    }

    public Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext.StudentSessions.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);

    public Task<StudentSession?> GetByRefreshTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken) =>
        dbContext.StudentSessions.SingleOrDefaultAsync(
            x => x.RefreshTokenHash == refreshTokenHash,
            cancellationToken);

    public async Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        var session = await dbContext.StudentSessions.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);
        session?.Revoke(revokedAt);
        dbContext.SecurityAuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RotateWithHistoryAndAuditAsync(StudentSession session, ConsumedStudentRefreshToken consumedToken, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        dbContext.ConsumedStudentRefreshTokens.Add(consumedToken);
        dbContext.SecurityAuditEvents.Add(auditEvent);
        try
        {
            // EF Core wraps the concurrency-checked session update and history insert in one transaction.
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            DetachFailedRotation(session, consumedToken, auditEvent);
            return false;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            // Another request already inserted this one-time refresh-token hash.
            DetachFailedRotation(session, consumedToken, auditEvent);
            return false;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number == 1205)
        {
            // SQL Server selected this concurrent refresh as the deadlock victim.
            // Treat it as a failed one-time rotation so the caller revokes the token family.
            DetachFailedRotation(session, consumedToken, auditEvent);
            return false;
        }
        catch (DbUpdateException)
        {
            DetachFailedRotation(session, consumedToken, auditEvent);
            throw;
        }
    }

    private void DetachFailedRotation(StudentSession session, ConsumedStudentRefreshToken consumedToken, SecurityAuditEvent auditEvent)
    {
        dbContext.Entry(consumedToken).State = EntityState.Detached;
        dbContext.Entry(session).State = EntityState.Detached;
        dbContext.Entry(auditEvent).State = EntityState.Detached;
    }

    public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.ConsumedStudentRefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeTokenFamilyAndAuditAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.StudentSessions
            .Where(x => x.TokenFamilyId == tokenFamilyId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(revokedAt);
        dbContext.SecurityAuditEvents.Add(auditEvent);
        // All family revocations and the corresponding security event commit together.
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> IsActiveAsync(
        Guid studentAccountId,
        Guid sessionId,
        DateTimeOffset now,
        TimeSpan inactivityLimit,
        CancellationToken cancellationToken) =>
        dbContext.StudentSessions.AnyAsync(
            x => x.Id == sessionId &&
                 x.StudentAccountId == studentAccountId &&
                 x.RevokedAt == null &&
                 x.RefreshTokenExpiresAt > now &&
                 x.LastActivityAt > now - inactivityLimit,
            cancellationToken);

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
