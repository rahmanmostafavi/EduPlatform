using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public interface IAdminMfaRecoveryResultRepository
{
    Task AddAsync(AdminMfaRecoveryResult result, CancellationToken cancellationToken);
    Task<AdminMfaRecoveryResult?> GetByHandleHashAsync(string handleHash, CancellationToken cancellationToken);
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
