using System.Data;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CoursePaymentConfirmationRepository(EduPlatformDbContext dbContext) : ICoursePaymentConfirmationRepository
{
    public async Task ConfirmVerifiedPaymentAsync(Guid attemptId,PaymentVerificationResult verification,CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verification);
        if(!verification.IsVerified || string.IsNullOrWhiteSpace(verification.TransactionReference) ||
            string.IsNullOrWhiteSpace(verification.CurrencyCode) || verification.ChargedAmount is null ||
            verification.GatewayFeeAmount is null || verification.VerifiedAt is null)
            throw new ArgumentException("A complete provider-verified payment is required.",nameof(verification));

        await using var transaction=await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable,cancellationToken);
        var attempt=await dbContext.PaymentAttempts.SingleOrDefaultAsync(x=>x.Id==attemptId,cancellationToken)
            ?? throw new KeyNotFoundException("Payment attempt not found.");
        if(attempt.ProviderPaymentReference is null)
        {
            if(attempt.Status!=PaymentAttemptStatus.Initiating)
                throw new InvalidOperationException("Payment attempt has no provider reference to verify.");
        }
        else if(!string.Equals(attempt.ProviderPaymentReference,verification.TransactionReference,StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Verified transaction does not match the payment attempt.");
        }
        var purchase=await dbContext.CoursePurchases.SingleOrDefaultAsync(x=>x.Id==attempt.CoursePurchaseId,cancellationToken)
            ?? throw new KeyNotFoundException("Course purchase not found.");
        purchase.ConfirmVerifiedPayment(attempt.ProviderCode,verification.TransactionReference,verification.CurrencyCode,
            verification.ChargedAmount.Value,verification.GatewayFeeAmount.Value,verification.VerifiedAt.Value);

        // Legacy purchases with an unknown historical share rate are deliberately not allocated.
        // New purchases always carry a server-owned rate snapshot.
        if (purchase.TeacherRevenueShareBasisPoints.HasValue)
        {
            var expectedLedger = CourseRevenueLedgerTransaction.AllocateVerifiedPayment(
                purchase, verification.VerifiedAt.Value);
            var existingLedger = await dbContext.CourseRevenueLedgerTransactions
                .Include(item => item.Lines)
                .SingleOrDefaultAsync(item => item.CoursePurchaseId == purchase.Id, cancellationToken);

            if (existingLedger is null)
            {
                await dbContext.CourseRevenueLedgerTransactions.AddAsync(expectedLedger, cancellationToken);
            }
            else if (existingLedger.SourceReference != expectedLedger.SourceReference ||
                     existingLedger.CurrencyCode != expectedLedger.CurrencyCode ||
                     existingLedger.GrossAmount != expectedLedger.GrossAmount ||
                     existingLedger.GatewayFeeAmount != expectedLedger.GatewayFeeAmount ||
                     existingLedger.NetAmount != expectedLedger.NetAmount ||
                     !existingLedger.Lines.OrderBy(line => line.LineNumber).SequenceEqual(
                         expectedLedger.Lines.OrderBy(line => line.LineNumber),
                         CourseRevenueLedgerLineComparer.Instance))
            {
                throw new InvalidOperationException("An existing revenue ledger allocation conflicts with the verified purchase.");
            }
        }

        attempt.MarkSucceeded(verification.TransactionReference,verification.VerifiedAt.Value);

        if(purchase.GrantsCourseEntitlement)
        {
            var entitlementExists=await dbContext.CourseEntitlements.AnyAsync(x=>x.CoursePurchaseId==purchase.Id,cancellationToken);
            if(!entitlementExists)
                await dbContext.CourseEntitlements.AddAsync(CourseEntitlement.Grant(purchase,verification.VerifiedAt.Value),cancellationToken);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}


internal sealed class CourseRevenueLedgerLineComparer : IEqualityComparer<CourseRevenueLedgerLine>
{
    public static CourseRevenueLedgerLineComparer Instance { get; } = new();
    public bool Equals(CourseRevenueLedgerLine? x, CourseRevenueLedgerLine? y) =>
        x is not null && y is not null && x.LineNumber == y.LineNumber &&
        x.AccountCode == y.AccountCode && x.Direction == y.Direction && x.Amount == y.Amount;
    public int GetHashCode(CourseRevenueLedgerLine obj) =>
        HashCode.Combine(obj.LineNumber, obj.AccountCode, obj.Direction, obj.Amount);
}
