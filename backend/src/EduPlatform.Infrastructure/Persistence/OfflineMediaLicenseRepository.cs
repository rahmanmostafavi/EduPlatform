using System.Data;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>Serializes ownership, nonce replay, and active-device checks with license insertion.</summary>
public sealed class OfflineMediaLicenseRepository(EduPlatformDbContext dbContext)
    : IOfflineMediaLicenseRepository
{
    public async Task<bool> IssueOrRenewAsync(OfflineMediaLicense license, int maximumActiveDevices,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(license);
        if (maximumActiveDevices <= 0) throw new ArgumentOutOfRangeException(nameof(maximumActiveDevices));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var accountIsActive = await dbContext.StudentAccounts.AnyAsync(x =>
            x.Id == license.StudentAccountId && x.Status == StudentAccountStatus.Active, cancellationToken);
        if (!accountIsActive)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var ownsEntitlement = await dbContext.CourseEntitlements.AnyAsync(x =>
            x.Id == license.CourseEntitlementId && x.StudentAccountId == license.StudentAccountId, cancellationToken);
        if (!ownsEntitlement)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // A nonce can authorize exactly one issuance, even across different devices.
        var nonceAlreadyUsed = await dbContext.OfflineMediaLicenses.AnyAsync(x =>
            x.ProofNonceHash == license.ProofNonceHash, cancellationToken);
        if (nonceAlreadyUsed)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var activeLicenses = await dbContext.OfflineMediaLicenses
            .Where(x => x.StudentAccountId == license.StudentAccountId &&
                x.RevokedAt == null && x.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        var activeDevices = activeLicenses.Select(x => x.DeviceId)
            .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

        if (!activeDevices.Contains(license.DeviceId) && activeDevices.Count >= maximumActiveDevices)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        foreach (var previous in activeLicenses.Where(x =>
            string.Equals(x.DeviceId, license.DeviceId, StringComparison.Ordinal)))
            previous.Revoke(now);

        dbContext.OfflineMediaLicenses.Add(license);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
