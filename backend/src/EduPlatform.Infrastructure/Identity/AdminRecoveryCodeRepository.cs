using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminRecoveryCodeRepository(EduPlatformDbContext dbContext) : IAdminRecoveryCodeRepository
{
    public async Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken)
    {
        await dbContext.AdminRecoveryCodes.AddRangeAsync(recoveryCodes, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken)
    {
        var affected = await dbContext.AdminRecoveryCodes
            .Where(x => x.AdminAccountId == adminAccountId && x.CodeHash == codeHash && x.ConsumedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ConsumedAt, consumedAt), cancellationToken);
        return affected == 1;
    }
}
