using System.Data;
using System.Security.Cryptography;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>
/// Persists purchases and their checkout idempotency records atomically.
/// SQL Server serializable isolation plus the unique key-hash primary key arbitrate concurrent retries.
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

    public async Task<CoursePurchase?> GetExistingIdempotentAsync(
        Guid studentAccountId,
        Guid courseId,
        byte[] keyHash,
        byte[] requestFingerprint,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var existing = await dbContext.Set<CheckoutIdempotencyRecord>()
            .FromSqlInterpolated($"SELECT * FROM [commerce].[CheckoutIdempotencyRecords] WITH (UPDLOCK, HOLDLOCK) WHERE [KeyHash] = {keyHash}")
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (existing.ExpiresAt <= now)
            throw new InvalidOperationException("checkout_idempotency_key_expired");
        if (existing.StudentAccountId != studentAccountId || existing.CourseId != courseId ||
            !CryptographicOperations.FixedTimeEquals(existing.RequestFingerprint, requestFingerprint))
            throw new InvalidOperationException("checkout_idempotency_key_conflict");

        var originalPurchase = await dbContext.CoursePurchases.SingleOrDefaultAsync(
            item => item.Id == existing.PurchaseId && item.StudentAccountId == studentAccountId,
            cancellationToken)
            ?? throw new InvalidOperationException("checkout_idempotency_record_inconsistent");

        await transaction.CommitAsync(cancellationToken);
        return originalPurchase;
    }

    public async Task<CoursePurchase> CreateIdempotentlyAsync(
        CoursePurchase purchase,
        byte[] keyHash,
        byte[] requestFingerprint,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        if (keyHash is not { Length: 32 })
            throw new ArgumentException("Idempotency key hash must contain 32 bytes.", nameof(keyHash));
        if (requestFingerprint is not { Length: 32 })
            throw new ArgumentException("Request fingerprint must contain 32 bytes.", nameof(requestFingerprint));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        // The primary-key index range is protected by SERIALIZABLE isolation, including
        // the absent-key range, so concurrent first requests cannot both create purchases.
        var existing = await dbContext.Set<CheckoutIdempotencyRecord>()
            .FromSqlInterpolated($"SELECT * FROM [commerce].[CheckoutIdempotencyRecords] WITH (UPDLOCK, HOLDLOCK) WHERE [KeyHash] = {keyHash}")
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            if (existing.ExpiresAt <= now)
                throw new InvalidOperationException("checkout_idempotency_key_expired");
            if (existing.StudentAccountId != purchase.StudentAccountId ||
                existing.CourseId != purchase.CourseId ||
                !CryptographicOperations.FixedTimeEquals(existing.RequestFingerprint, requestFingerprint))
                throw new InvalidOperationException("checkout_idempotency_key_conflict");

            var originalPurchase = await dbContext.CoursePurchases.SingleOrDefaultAsync(
                item => item.Id == existing.PurchaseId &&
                    item.StudentAccountId == purchase.StudentAccountId,
                cancellationToken)
                ?? throw new InvalidOperationException("checkout_idempotency_record_inconsistent");

            await transaction.CommitAsync(cancellationToken);
            return originalPurchase;
        }

        var alreadyOwned = await dbContext.CourseEntitlements.AnyAsync(
            entitlement => entitlement.StudentAccountId == purchase.StudentAccountId &&
                entitlement.CourseVersionId == purchase.CourseVersionId,
            cancellationToken);
        var alreadyPending = await dbContext.CoursePurchases.AnyAsync(
            item => item.StudentAccountId == purchase.StudentAccountId &&
                item.CourseId == purchase.CourseId &&
                item.CourseVersionId == purchase.CourseVersionId &&
                (item.Status == CoursePurchaseStatus.PendingPayment ||
                 item.Status == CoursePurchaseStatus.PendingCompletion),
            cancellationToken);

        if (alreadyOwned || alreadyPending)
            throw new InvalidOperationException("A purchase or entitlement for this course version already exists.");

        var record = new CheckoutIdempotencyRecord(
            keyHash.ToArray(),
            purchase.StudentAccountId,
            purchase.CourseId,
            requestFingerprint.ToArray(),
            purchase.Id,
            now,
            now.AddHours(24));

        await dbContext.CoursePurchases.AddAsync(purchase, cancellationToken);
        await dbContext.Set<CheckoutIdempotencyRecord>().AddAsync(record, cancellationToken);

        if (purchase.GrantsCourseEntitlement)
        {
            var entitlement = CourseEntitlement.Grant(purchase, timeProvider.GetUtcNow());
            await dbContext.CourseEntitlements.AddAsync(entitlement, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return purchase;
    }
}
