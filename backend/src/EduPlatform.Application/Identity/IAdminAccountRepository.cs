using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public interface IAdminAccountRepository
{
    Task<AdminAccount?> GetByIdAsync(Guid adminAccountId, CancellationToken cancellationToken);
    Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken);
    Task<bool> AnyAsync(CancellationToken cancellationToken);
    Task AddAsync(AdminAccount account, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<bool> TryConsumeTotpStepAsync(Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken);
}
