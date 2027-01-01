namespace EduPlatform.Application.Identity;
public sealed class ExceptionalRecoveryEvidenceCaptureService(IExceptionalRecoveryEvidenceCaptureRepository repository)
{
 public const string RequiredPermission = "student.account.exceptional-recovery.evidence.capture";
 public Task<ExceptionalRecoveryEvidenceCaptureResult> CaptureAsync(Guid caseId,Guid adminAccountId,Guid adminSessionId,string correlationId,CancellationToken cancellationToken=default)
 {
  if(caseId==Guid.Empty||adminAccountId==Guid.Empty||adminSessionId==Guid.Empty) throw new ArgumentException("A recovery case and authenticated administrator session are required.");
  ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
  if(correlationId.Length>80) throw new ArgumentOutOfRangeException(nameof(correlationId));
  return repository.CaptureAsync(caseId,adminAccountId,adminSessionId,correlationId.Trim(),cancellationToken);
 }
}
