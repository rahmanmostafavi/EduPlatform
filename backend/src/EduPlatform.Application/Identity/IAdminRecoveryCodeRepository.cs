using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public interface IAdminRecoveryCodeRepository
{
    Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken);
    Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken);
    Task<int> RevokeAllUnconsumedAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
        Task.FromResult(0);
}
