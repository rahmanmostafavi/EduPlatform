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
        var eligibleCases = await db.ExceptionalRecoveryCases
            .FromSqlInterpolated($"""
                SELECT TOP ({BatchSize}) c.*
                FROM [identity].[ExceptionalRecoveryCases] AS c WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
                WHERE c.[ClosedAt] IS NOT NULL
                  AND c.[RetentionDeadline] IS NOT NULL
                  AND c.[RetentionDeadline] <= {now}
                  AND c.[IsUnderLegalHold] = 0
                  AND EXISTS (
                      SELECT 1
                      FROM [identity].[ExceptionalRecoveryEvidence] AS e
                      WHERE e.[CaseId] = c.[Id] AND e.[DeletedAt] IS NULL)
                ORDER BY c.[RetentionDeadline], c.[Id]
                """)
            .ToListAsync(cancellationToken);

        if (eligibleCases.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var caseIds = eligibleCases.Select(x => x.Id).ToArray();
        var evidenceItems = await db.ExceptionalRecoveryEvidence
            .Where(x => caseIds.Contains(x.CaseId) && x.DeletedAt == null)
            .OrderBy(x => x.CaseId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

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
