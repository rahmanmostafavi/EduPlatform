namespace EduPlatform.Application.Identity;

public interface IExceptionalRecoveryLegalHoldRepository
{
    Task<bool> PlaceAsync(Guid caseId, Guid adminAccountId, string reference, DateTimeOffset occurredAt, CancellationToken cancellationToken);
    Task<bool> ReleaseAsync(Guid caseId, Guid adminAccountId, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
