using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class AdminMfaRecoveryResultRepository(EduPlatformDbContext dbContext) : IAdminMfaRecoveryResultRepository
{
    public async Task AddAsync(AdminMfaRecoveryResult result, CancellationToken cancellationToken)
    {
        await dbContext.Set<AdminMfaRecoveryResult>().AddAsync(result, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<AdminMfaRecoveryResult?> GetByHandleHashAsync(string handleHash, CancellationToken cancellationToken) =>
        dbContext.Set<AdminMfaRecoveryResult>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.HandleHash == handleHash, cancellationToken);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.Set<AdminMfaRecoveryResult>().Where(x => x.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
}
