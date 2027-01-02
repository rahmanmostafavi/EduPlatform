namespace EduPlatform.Application.Identity;

/// <summary>Coordinates audited legal-hold changes. A false result means no state was changed.</summary>
public sealed class ExceptionalRecoveryLegalHoldService(IExceptionalRecoveryLegalHoldRepository repository)
{
    public Task<bool> PlaceAsync(Guid caseId, Guid adminAccountId, string legalBasisReference, DateTimeOffset occurredAt, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(legalBasisReference);
        if (legalBasisReference.Length > 160) throw new ArgumentOutOfRangeException(nameof(legalBasisReference));
        if (caseId == Guid.Empty || adminAccountId == Guid.Empty) throw new ArgumentException("A case and administrator are required.");
        return repository.PlaceAsync(caseId, adminAccountId, legalBasisReference.Trim(), occurredAt, cancellationToken);
    }

    public Task<bool> ReleaseAsync(Guid caseId, Guid adminAccountId, DateTimeOffset occurredAt, CancellationToken cancellationToken = default)
    {
        if (caseId == Guid.Empty || adminAccountId == Guid.Empty) throw new ArgumentException("A case and administrator are required.");
        return repository.ReleaseAsync(caseId, adminAccountId, occurredAt, cancellationToken);
    }
}
