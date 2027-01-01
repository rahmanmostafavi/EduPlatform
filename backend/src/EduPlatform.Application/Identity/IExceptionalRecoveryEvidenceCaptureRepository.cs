using EduPlatform.Domain.Identity;
namespace EduPlatform.Application.Identity;
public enum ExceptionalRecoveryEvidenceCaptureStatus { Captured=1, AlreadyCaptured=2, NotFound=3, Unauthorized=4, InvalidEvidence=5 }
public sealed record ExceptionalRecoveryEvidenceCaptureResult(ExceptionalRecoveryEvidenceCaptureStatus Status,int EvidenceRecordsStored,IReadOnlyList<string> ValidationIssues);
public interface IExceptionalRecoveryEvidenceCaptureRepository
{
 Task<ExceptionalRecoveryEvidenceCaptureResult> CaptureAsync(Guid caseId,Guid adminAccountId,Guid adminSessionId,string correlationId,CancellationToken cancellationToken);
}
