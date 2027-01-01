using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Serializes legal-hold transitions and persists case state plus immutable history atomically.</summary>
public sealed class ExceptionalRecoveryLegalHoldRepository(
    EduPlatformDbContext db,
    IAdminIdentityTransaction transaction) : IExceptionalRecoveryLegalHoldRepository
{
    public Task<bool> PlaceAsync(Guid caseId, Guid adminAccountId, string reference, DateTimeOffset occurredAt, CancellationToken cancellationToken) =>
        transaction.ExecuteAsync(async ct =>
        {
            var adminIsActive = await db.AdminAccounts.AnyAsync(
                x => x.Id == adminAccountId && x.Status == AdminAccountStatus.Active, ct);
            if (!adminIsActive) return false;

            // Acquire an update lock before reading mutable case state. Under concurrent
            // serializable requests this avoids shared-to-exclusive lock conversion deadlocks.
            var recoveryCase = await db.ExceptionalRecoveryCases
                .FromSqlInterpolated($"SELECT * FROM [identity].[ExceptionalRecoveryCases] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {caseId}")
                .SingleOrDefaultAsync(ct);
            if (recoveryCase is null || recoveryCase.ClosedAt is null || recoveryCase.IsUnderLegalHold ||
                occurredAt < recoveryCase.ClosedAt)
                return false;

            // Cryptographic erasure is irreversible; do not accept a hold after any
            // evidence for this case has already been erased.
            var hasErasedEvidence = await db.ExceptionalRecoveryEvidence
                .AnyAsync(x => x.CaseId == caseId && x.DeletedAt != null, ct);
            if (hasErasedEvidence) return false;

            var latest = await db.ExceptionalRecoveryLegalHoldEvents
                .Where(x => x.CaseId == caseId)
                .OrderByDescending(x => x.OccurredAt)
                .ThenByDescending(x => x.Id)
                .FirstOrDefaultAsync(ct);
            if (latest is not null &&
                (latest.Action != ExceptionalRecoveryLegalHoldAction.Released || occurredAt < latest.OccurredAt))
                return false;

            recoveryCase.PlaceLegalHold(adminAccountId, reference, occurredAt);
            db.ExceptionalRecoveryLegalHoldEvents.Add(
                ExceptionalRecoveryLegalHoldEvent.Place(caseId, adminAccountId, reference, occurredAt));
            await db.SaveChangesAsync(ct);
            return true;
        }, result => result, cancellationToken);

    public Task<bool> ReleaseAsync(Guid caseId, Guid adminAccountId, DateTimeOffset occurredAt, CancellationToken cancellationToken) =>
        transaction.ExecuteAsync(async ct =>
        {
            var adminIsActive = await db.AdminAccounts.AnyAsync(
                x => x.Id == adminAccountId && x.Status == AdminAccountStatus.Active, ct);
            if (!adminIsActive) return false;

            // Acquire an update lock before reading mutable case state. Under concurrent
            // serializable requests this avoids shared-to-exclusive lock conversion deadlocks.
            var recoveryCase = await db.ExceptionalRecoveryCases
                .FromSqlInterpolated($"SELECT * FROM [identity].[ExceptionalRecoveryCases] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {caseId}")
                .SingleOrDefaultAsync(ct);
            if (recoveryCase is null || !recoveryCase.IsUnderLegalHold ||
                recoveryCase.LegalHoldPlacedAt is null || occurredAt < recoveryCase.LegalHoldPlacedAt)
                return false;

            var latest = await db.ExceptionalRecoveryLegalHoldEvents
                .Where(x => x.CaseId == caseId)
                .OrderByDescending(x => x.OccurredAt)
                .ThenByDescending(x => x.Id)
                .FirstOrDefaultAsync(ct);
            if (latest is null || latest.Action != ExceptionalRecoveryLegalHoldAction.Placed ||
                occurredAt < latest.OccurredAt)
                return false;

            recoveryCase.ReleaseLegalHold(adminAccountId, occurredAt);
            db.ExceptionalRecoveryLegalHoldEvents.Add(
                ExceptionalRecoveryLegalHoldEvent.Release(caseId, adminAccountId, occurredAt));
            await db.SaveChangesAsync(ct);
            return true;
        }, result => result, cancellationToken);
}
