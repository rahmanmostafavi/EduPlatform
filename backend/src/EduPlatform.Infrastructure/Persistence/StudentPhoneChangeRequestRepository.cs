using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>SQL-backed, serializable phone-change request lifecycle.</summary>
public sealed class StudentPhoneChangeRequestRepository(EduPlatformDbContext dbContext)
    : IStudentPhoneChangeRequestRepository
{
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);

    public async Task<bool> CreatePendingAsync(
        StudentPhoneChangeRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var overlapping = await dbContext.StudentPhoneChangeRequests
            .Where(x => x.Status == StudentPhoneChangeRequestStatus.Pending &&
                (x.StudentAccountId == request.StudentAccountId ||
                 x.NewPhoneNumberE164 == request.NewPhoneNumberE164))
            .ToListAsync(cancellationToken);

        foreach (var pending in overlapping.Where(x => x.ExpiresAt <= now))
            pending.Expire(now);

        if (overlapping.Any(x => x.ExpiresAt > now))
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var account = await dbContext.StudentAccounts.SingleOrDefaultAsync(
            x => x.Id == request.StudentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            !string.Equals(account.PhoneNumberE164, request.CurrentPhoneNumberE164, StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var sessionIsActive = await dbContext.StudentSessions.AnyAsync(x =>
            x.Id == request.InitiatingSessionId &&
            x.StudentAccountId == request.StudentAccountId &&
            x.RevokedAt == null &&
            x.RefreshTokenExpiresAt > now &&
            x.LastActivityAt > now - InactivityLimit, cancellationToken);
        if (!sessionIsActive)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var destinationIsOwned = await dbContext.StudentAccounts.AnyAsync(
            x => x.PhoneNumberE164 == request.NewPhoneNumberE164, cancellationToken);
        if (destinationIsOwned)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.StudentPhoneChangeRequests.Add(request);
        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            now, "student.phone_change.requested", request.StudentAccountId,
            request.InitiatingSessionId, "pending", "student"));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }
    }

    public async Task<StudentPhoneChangeRequest?> GetPendingAsync(
        Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await dbContext.StudentPhoneChangeRequests.SingleOrDefaultAsync(
            x => x.Id == requestId && x.StudentAccountId == accountId &&
                 x.Status == StudentPhoneChangeRequestStatus.Pending, cancellationToken);
        if (request is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (request.ExpiresAt <= now)
        {
            request.Expire(now);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    public async Task<StudentPhoneChangeRequest?> GetLatestPendingAsync(
        Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await dbContext.StudentPhoneChangeRequests
            .Where(x => x.StudentAccountId == accountId &&
                x.Status == StudentPhoneChangeRequestStatus.Pending)
            .OrderByDescending(x => x.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (request is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (request.ExpiresAt <= now)
        {
            request.Expire(now);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    public async Task<bool> CancelPendingAsync(
        Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await dbContext.StudentPhoneChangeRequests.SingleOrDefaultAsync(
            x => x.Id == requestId && x.StudentAccountId == accountId &&
                 x.Status == StudentPhoneChangeRequestStatus.Pending, cancellationToken);
        if (request is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        if (request.ExpiresAt <= now)
        {
            request.Expire(now);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        request.Cancel(now);
        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            now, "student.phone_change.cancelled", accountId, request.InitiatingSessionId,
            "success", "student"));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CompleteAsync(
        Guid accountId,
        Guid requestId,
        DateTimeOffset changedAt,
        Func<StudentPhoneChangeRequest, CancellationToken, Task<bool>> verifyOwnershipCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyOwnershipCodes);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var request = await dbContext.StudentPhoneChangeRequests.SingleOrDefaultAsync(
            x => x.Id == requestId && x.StudentAccountId == accountId &&
                 x.Status == StudentPhoneChangeRequestStatus.Pending, cancellationToken);
        if (request is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        if (request.ExpiresAt <= changedAt)
        {
            request.Expire(changedAt);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var account = await dbContext.StudentAccounts.SingleOrDefaultAsync(
            x => x.Id == accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            !string.Equals(account.PhoneNumberE164, request.CurrentPhoneNumberE164, StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var destinationIsOwned = await dbContext.StudentAccounts.AnyAsync(
            x => x.Id != accountId && x.PhoneNumberE164 == request.NewPhoneNumberE164,
            cancellationToken);
        if (destinationIsOwned)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // A failed OTP attempt is committed so the OTP attempt counters cannot be rolled back.
        if (!await verifyOwnershipCodes(request, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        account.ChangePhoneNumber(request.NewPhoneNumberE164);
        request.Complete(changedAt);
        var sessions = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == accountId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
            session.Revoke(changedAt);

        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            changedAt, "student.phone.changed", accountId, request.InitiatingSessionId,
            "success", "student"));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }
    }
}
