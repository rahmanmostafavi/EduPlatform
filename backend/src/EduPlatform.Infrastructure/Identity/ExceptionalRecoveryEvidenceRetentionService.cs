using System.Data;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>
/// Performs irreversible, audited cryptographic erasure for closed recovery cases whose
/// five-year retention deadline has elapsed. Legal-hold transitions serialize on the
/// same case row, so either the hold wins or erasure commits first.
/// </summary>
public sealed class ExceptionalRecoveryEvidenceRetentionService(
    EduPlatformDbContext db,
    TimeProvider timeProvider)
{
    public const int BatchSize = 100;

    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var now = timeProvider.GetUtcNow();
        // Select evidence rows, not cases, so a single case with a large evidence
        // history cannot exceed the bounded transaction batch. Locking the parent
        // case rows serializes this selection against legal-hold placement/release.
        var evidenceItems = await db.ExceptionalRecoveryEvidence
            .FromSqlInterpolated($"""
                SELECT TOP ({BatchSize}) e.*
                FROM [identity].[ExceptionalRecoveryEvidence] AS e
                INNER JOIN [identity].[ExceptionalRecoveryCases] AS c WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
                    ON c.[Id] = e.[CaseId]
                WHERE c.[ClosedAt] IS NOT NULL
                  AND c.[RetentionDeadline] IS NOT NULL
                  AND c.[RetentionDeadline] <= {now}
                  AND c.[IsUnderLegalHold] = 0
                  AND e.[DeletedAt] IS NULL
                ORDER BY e.[CapturedAt], e.[Id]
                """)
            .ToListAsync(cancellationToken);

        if (evidenceItems.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var correlationId = $"retention-{Guid.NewGuid():N}";
        foreach (var evidence in evidenceItems)
        {
            evidence.MarkDeleted(now);
            db.ExceptionalRecoveryEvidenceAccess.Add(
                ExceptionalRecoveryEvidenceAccess.CreateSystem(
                    evidence.CaseId,
                    evidence.Id,
                    RecoveryEvidenceAction.Delete,
                    now,
                    correlationId));
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return evidenceItems.Count;
    }
}
