using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminAccountRepository(EduPlatformDbContext dbContext) : IAdminAccountRepository
{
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

    public async Task<bool> TryConsumeTotpStepAsync(
        Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken)
    {
        var affected = await dbContext.AdminAccounts
            .Where(x => x.Id == adminAccountId &&
                        x.Status == AdminAccountStatus.Active &&
                        (x.LastTotpAcceptedStep == null || x.LastTotpAcceptedStep < timeStep))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LastTotpAcceptedStep, (long?)timeStep)
                .SetProperty(x => x.UpdatedAt, acceptedAt), cancellationToken);
        if (affected != 1) return false;

        // ExecuteUpdate bypasses EF's change tracker and advances the SQL rowversion.
        // Refresh any already tracked instance before a later SaveChanges in this transaction.
        var tracked = dbContext.ChangeTracker.Entries<AdminAccount>()
            .FirstOrDefault(entry => entry.Entity.Id == adminAccountId);
        if (tracked is not null)
            await tracked.ReloadAsync(cancellationToken);

        return true;
    }
}
