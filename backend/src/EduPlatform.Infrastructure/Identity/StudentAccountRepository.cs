using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class StudentAccountRepository(EduPlatformDbContext dbContext) : IStudentAccountRepository
{
    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.AnyAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public async Task AddAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        await dbContext.StudentAccounts.AddAsync(account, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            throw new DuplicateStudentPhoneException();
        }
    }

    public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);

    public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);

    public async Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        dbContext.Entry(account).State = EntityState.Modified;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
        Guid accountId,
        string expectedCurrentPhoneNumberE164,
        string newPhoneNumberE164,
        DateTimeOffset changedAt,
        Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyOwnershipCodes);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var account = await dbContext.StudentAccounts
            .SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);
        // GetByIdAsync may already have tracked this account before the transaction began.
        // Refresh it under the transaction so a concurrent phone/status change cannot be hidden
        // by EF Core's identity resolution returning stale tracked values.
        if (account is not null)
        {
            await dbContext.Entry(account).ReloadAsync(cancellationToken);
            if (dbContext.Entry(account).State == EntityState.Detached)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        if (account is null || account.Status != StudentAccountStatus.Active ||
            !string.Equals(account.PhoneNumberE164, expectedCurrentPhoneNumberE164, StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var phoneInUse = await dbContext.StudentAccounts
            .AnyAsync(x => x.Id != accountId && x.PhoneNumberE164 == newPhoneNumberE164, cancellationToken);
        if (phoneInUse)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        if (!await verifyOwnershipCodes(cancellationToken))
        {
            // Persist failed-attempt counters/expiry transitions, but do not change the account.
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        account.ChangePhoneNumber(newPhoneNumberE164);
        var sessions = await dbContext.StudentSessions
            .Where(x => x.StudentAccountId == accountId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
            session.Revoke(changedAt);

        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            changedAt, "student.phone.changed", accountId, null, "success", "student"));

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
