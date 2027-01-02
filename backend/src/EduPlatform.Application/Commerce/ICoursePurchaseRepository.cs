using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

/// <summary>Persistence boundary for student course purchases.</summary>
public interface ICoursePurchaseRepository
{
    Task<bool> HasEntitlementOrOpenPurchaseAsync(
        Guid studentAccountId,
        Guid courseId,
        Guid courseVersionId,
        CancellationToken cancellationToken);

    Task AddAsync(CoursePurchase purchase, CancellationToken cancellationToken);

    Task<CoursePurchase?> GetExistingIdempotentAsync(
        Guid studentAccountId,
        Guid courseId,
        byte[] keyHash,
        byte[] requestFingerprint,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically creates a purchase and its idempotency record, or returns the original
    /// purchase for an identical, unexpired retry. The key hash is globally unique.
    /// </summary>
    Task<CoursePurchase> CreateIdempotentlyAsync(
        CoursePurchase purchase,
        byte[] keyHash,
        byte[] requestFingerprint,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
