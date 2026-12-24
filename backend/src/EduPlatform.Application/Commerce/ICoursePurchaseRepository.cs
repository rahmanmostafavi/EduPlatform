using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

/// <summary>Persistence boundary for student course purchases.</summary>
public interface ICoursePurchaseRepository
{
    /// <summary>
    /// Checks for an existing entitlement or an incomplete purchase for the same student,
    /// course, and published version. The database must also enforce race-safe uniqueness.
    /// </summary>
    Task<bool> HasEntitlementOrOpenPurchaseAsync(
        Guid studentAccountId,
        Guid courseId,
        Guid courseVersionId,
        CancellationToken cancellationToken);

    Task AddAsync(CoursePurchase purchase, CancellationToken cancellationToken);
}
