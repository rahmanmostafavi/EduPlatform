using System.Data;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class StudentAccountRepository(EduPlatformDbContext dbContext) : IStudentAccountRepository, IStudentAccountDeletionRepository
{
    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => dbContext.StudentAccounts.AnyAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);
    public async Task AddAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        await dbContext.StudentAccounts.AddAsync(account, cancellationToken);
        try { await dbContext.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627) { throw new DuplicateStudentPhoneException(); }
    }
    public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) => dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);
    public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);
    public async Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken)
    {
        dbContext.Entry(account).State = EntityState.Modified;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
    public async Task<bool> VerifyPendingAccountAndConsumeOtpAsync(
        string phoneNumberE164,
        DateTimeOffset verifiedAt,
        Func<CancellationToken, Task<bool>> verifyOtp,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyOtp);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var account = await dbContext.StudentAccounts.SingleOrDefaultAsync(
            x => x.PhoneNumberE164 == phoneNumberE164, cancellationToken);
        if (account is not null)
        {
            await dbContext.Entry(account).ReloadAsync(cancellationToken);
            if (dbContext.Entry(account).State == EntityState.Detached)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        if (account is null || account.Status != StudentAccountStatus.PendingVerification)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // A failed OTP attempt is intentionally committed so its attempt counter
        // cannot be rolled back by the account-activation transaction.
        if (!await verifyOtp(cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        account.VerifyPhone();
        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            verifiedAt, "student.phone.verified", account.Id, null, "success", "student"));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId, string expectedCurrentPhoneNumberE164,
        string newPhoneNumberE164, DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyOwnershipCodes);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var account = await dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);
        if (account is not null)
        {
            await dbContext.Entry(account).ReloadAsync(cancellationToken);
            if (dbContext.Entry(account).State == EntityState.Detached) { await transaction.RollbackAsync(cancellationToken); return false; }
        }
        if (account is null || account.Status != StudentAccountStatus.Active || !string.Equals(account.PhoneNumberE164, expectedCurrentPhoneNumberE164, StringComparison.Ordinal))
        { await transaction.RollbackAsync(cancellationToken); return false; }
        var phoneInUse = await dbContext.StudentAccounts.AnyAsync(x => x.Id != accountId && x.PhoneNumberE164 == newPhoneNumberE164, cancellationToken);
        if (phoneInUse) { await transaction.RollbackAsync(cancellationToken); return false; }
        if (!await verifyOwnershipCodes(cancellationToken)) { await transaction.CommitAsync(cancellationToken); return false; }
        account.ChangePhoneNumber(newPhoneNumberE164);
        var sessions = await dbContext.StudentSessions.Where(x => x.StudentAccountId == accountId && x.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(changedAt);
        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(changedAt, "student.phone.changed", accountId, null, "success", "student"));
        try { await dbContext.SaveChangesAsync(cancellationToken); await transaction.CommitAsync(cancellationToken); return true; }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        { await transaction.RollbackAsync(cancellationToken); return false; }
    }
    public async Task<bool> ConfirmDeletionAsync(Guid accountId, string expectedPhoneNumberE164, DateTimeOffset deletedAt,
        Func<CancellationToken, Task<bool>> verifyDeletionCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyDeletionCode);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var account = await dbContext.StudentAccounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);
        if (account is not null)
        {
            await dbContext.Entry(account).ReloadAsync(cancellationToken);
            if (dbContext.Entry(account).State == EntityState.Detached) { await transaction.RollbackAsync(cancellationToken); return false; }
        }
        if (account is null || account.Status != StudentAccountStatus.Active || !string.Equals(account.PhoneNumberE164, expectedPhoneNumberE164, StringComparison.Ordinal)) { await transaction.RollbackAsync(cancellationToken); return false; }
        if (!await verifyDeletionCode(cancellationToken)) { await transaction.CommitAsync(cancellationToken); return false; }
        account.MarkDeleted(deletedAt);
        var sessions = await dbContext.StudentSessions.Where(x => x.StudentAccountId == accountId && x.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var session in sessions) session.Revoke(deletedAt);
        var offlineLicenses = await dbContext.OfflineMediaLicenses
            .Where(x => x.StudentAccountId == accountId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var license in offlineLicenses) license.Revoke(deletedAt);
        dbContext.SecurityAuditEvents.Add(SecurityAuditEvent.Create(deletedAt, "student.account.deleted", accountId, null, "success", "student"));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
