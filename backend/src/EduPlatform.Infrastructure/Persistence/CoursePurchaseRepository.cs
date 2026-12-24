using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>
/// Persists purchases and, for zero-payable purchases, their entitlement atomically.
/// Filtered unique indexes remain the final protection against concurrent duplicate requests.
/// </summary>
public sealed class CoursePurchaseRepository(
    EduPlatformDbContext dbContext,
    TimeProvider timeProvider) : ICoursePurchaseRepository
{
    public async Task<bool> HasEntitlementOrOpenPurchaseAsync(
        Guid studentAccountId,
        Guid courseId,
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        var ownsVersion = await dbContext.CourseEntitlements.AnyAsync(
            entitlement => entitlement.StudentAccountId == studentAccountId &&
                entitlement.CourseVersionId == courseVersionId,
            cancellationToken);

        if (ownsVersion)
            return true;

        return await dbContext.CoursePurchases.AnyAsync(
            purchase => purchase.StudentAccountId == studentAccountId &&
                purchase.CourseId == courseId &&
                purchase.CourseVersionId == courseVersionId &&
                (purchase.Status == CoursePurchaseStatus.PendingPayment ||
                 purchase.Status == CoursePurchaseStatus.PendingCompletion),
            cancellationToken);
    }

    public async Task AddAsync(CoursePurchase purchase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(purchase);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.CoursePurchases.AddAsync(purchase, cancellationToken);

        if (purchase.GrantsCourseEntitlement)
        {
            var entitlement = CourseEntitlement.Grant(purchase, timeProvider.GetUtcNow());
            await dbContext.CourseEntitlements.AddAsync(entitlement, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
