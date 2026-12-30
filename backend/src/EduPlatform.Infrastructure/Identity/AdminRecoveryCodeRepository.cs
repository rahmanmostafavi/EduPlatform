using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminRecoveryCodeRepository(EduPlatformDbContext dbContext) : IAdminRecoveryCodeRepository
{
    public Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken) =>
        dbContext.AdminRecoveryCodes.AddRangeAsync(recoveryCodes, cancellationToken);

    public async Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken)
    {
        var affected = await dbContext.AdminRecoveryCodes
            .Where(x => x.AdminAccountId == adminAccountId && x.CodeHash == codeHash && x.ConsumedAt == null)
            // Enforce account status and lockout in the same SQL statement that consumes the code.
            // This closes the race where a sign-in request loaded the account before another
            // request reached the lockout threshold.
            .Where(x => dbContext.AdminAccounts.Any(account =>
                account.Id == x.AdminAccountId &&
                account.Status == AdminAccountStatus.Active &&
                (account.LockedOutUntil == null || account.LockedOutUntil <= consumedAt)))
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ConsumedAt, consumedAt), cancellationToken);
        return affected == 1;
    }

    public Task<int> RevokeAllUnconsumedAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
        dbContext.AdminRecoveryCodes
            .Where(x => x.AdminAccountId == adminAccountId && x.ConsumedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ConsumedAt, revokedAt), cancellationToken);
}
