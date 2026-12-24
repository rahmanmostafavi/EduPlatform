using System.Data;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>
/// Commits payment state and course entitlement together. Serializable isolation plus unique
/// database indexes protect concurrent/replayed confirmations; the domain operation is idempotent
/// for the same provider transaction.
/// </summary>
public sealed class CoursePaymentConfirmationRepository(EduPlatformDbContext dbContext)
    : ICoursePaymentConfirmationRepository
{
    public async Task ConfirmVerifiedPaymentAsync(
        Guid purchaseId,
        string providerCode,
        PaymentVerificationResult verification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verification);
        if (!verification.IsVerified ||
            string.IsNullOrWhiteSpace(verification.TransactionReference) ||
            string.IsNullOrWhiteSpace(verification.CurrencyCode) ||
            verification.ChargedAmount is null ||
            verification.GatewayFeeAmount is null ||
            verification.VerifiedAt is null)
            throw new ArgumentException("A complete provider-verified payment is required.", nameof(verification));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var purchase = await dbContext.CoursePurchases.SingleOrDefaultAsync(
            item => item.Id == purchaseId, cancellationToken)
            ?? throw new KeyNotFoundException("The course purchase was not found.");

        purchase.ConfirmVerifiedPayment(
            providerCode,
            verification.TransactionReference,
            verification.CurrencyCode,
            verification.ChargedAmount.Value,
            verification.GatewayFeeAmount.Value,
            verification.VerifiedAt.Value);

        if (purchase.GrantsCourseEntitlement)
        {
            var entitlementExists = await dbContext.CourseEntitlements.AnyAsync(
                item => item.CoursePurchaseId == purchase.Id, cancellationToken);

            if (!entitlementExists)
            {
                await dbContext.CourseEntitlements.AddAsync(
                    CourseEntitlement.Grant(purchase, verification.VerifiedAt.Value),
                    cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
