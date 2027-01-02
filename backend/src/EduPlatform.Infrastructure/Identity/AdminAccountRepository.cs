using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminAccountRepository(EduPlatformDbContext dbContext) : IAdminAccountRepository
{
    private const int MaximumFailedSignInAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public Task<AdminAccount?> GetByIdAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
        dbContext.AdminAccounts.SingleOrDefaultAsync(x => x.Id == adminAccountId, cancellationToken);

    public Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
        dbContext.AdminAccounts.SingleOrDefaultAsync(x => x.NormalizedUsername == normalizedUsername, cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        dbContext.AdminAccounts.AnyAsync(cancellationToken);

    public async Task AddAsync(AdminAccount account, CancellationToken cancellationToken)
    {
        await dbContext.AdminAccounts.AddAsync(account, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException && sqlException.Number is 2601 or 2627)
        {
            throw new InvalidOperationException("An administrator account with this username already exists.", exception);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task RegisterFailedSignInAsync(
        Guid adminAccountId, DateTimeOffset failedAt, CancellationToken cancellationToken)
    {
        var affected = await dbContext.AdminAccounts
            .Where(x => x.Id == adminAccountId &&
                        (x.LockedOutUntil == null || x.LockedOutUntil <= failedAt))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.FailedSignInAttempts,
                    x => x.LockedOutUntil != null && x.LockedOutUntil <= failedAt
                        ? 1
                        : x.FailedSignInAttempts + 1)
                .SetProperty(x => x.LockedOutUntil,
                    x => x.LockedOutUntil != null && x.LockedOutUntil <= failedAt
                        ? (DateTimeOffset?)null
                        : x.FailedSignInAttempts + 1 >= MaximumFailedSignInAttempts
                            ? failedAt.Add(LockoutDuration)
                            : x.LockedOutUntil)
                .SetProperty(x => x.UpdatedAt, failedAt), cancellationToken);

        // ExecuteUpdate bypasses EF's change tracker and advances the SQL rowversion.
        var tracked = dbContext.ChangeTracker.Entries<AdminAccount>()
            .FirstOrDefault(entry => entry.Entity.Id == adminAccountId);
        if (affected == 1 && tracked is not null)
            await tracked.ReloadAsync(cancellationToken);
    }

    public async Task ClearFailedSignInAttemptsAsync(
        Guid adminAccountId, DateTimeOffset succeededAt, CancellationToken cancellationToken)
    {
        await dbContext.AdminAccounts
            .Where(x => x.Id == adminAccountId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.FailedSignInAttempts, 0)
                .SetProperty(x => x.LockedOutUntil, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, succeededAt), cancellationToken);

        var tracked = dbContext.ChangeTracker.Entries<AdminAccount>()
            .FirstOrDefault(entry => entry.Entity.Id == adminAccountId);
        if (tracked is not null)
            await tracked.ReloadAsync(cancellationToken);
    }

    public async Task<bool> TryConsumeTotpStepAsync(
        Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken)
    {
        var affected = await dbContext.AdminAccounts
            .Where(x => x.Id == adminAccountId &&
                        x.Status == AdminAccountStatus.Active &&
                        (x.LockedOutUntil == null || x.LockedOutUntil <= acceptedAt) &&
                        (x.LastTotpAcceptedStep == null || x.LastTotpAcceptedStep < timeStep))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LastTotpAcceptedStep, (long?)timeStep)
                .SetProperty(x => x.UpdatedAt, acceptedAt), cancellationToken);
        if (affected != 1) return false;

        // ExecuteUpdate bypasses EF's change tracker and advances the SQL rowversion.
        var tracked = dbContext.ChangeTracker.Entries<AdminAccount>()
            .FirstOrDefault(entry => entry.Entity.Id == adminAccountId);
        if (tracked is not null)
            await tracked.ReloadAsync(cancellationToken);

        return true;
    }
}
