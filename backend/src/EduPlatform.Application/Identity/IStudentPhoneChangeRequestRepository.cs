using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Atomic persistence operations for student phone-change requests.</summary>
public interface IStudentPhoneChangeRequestRepository
{
    Task<bool> CreatePendingAsync(StudentPhoneChangeRequest request, DateTimeOffset now, CancellationToken cancellationToken);
    Task<StudentPhoneChangeRequest?> GetPendingAsync(Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken);\n    Task<StudentPhoneChangeRequest?> GetLatestPendingAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> CancelPendingAsync(Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(
        Guid accountId,
        Guid requestId,
        DateTimeOffset changedAt,
        Func<StudentPhoneChangeRequest, CancellationToken, Task<bool>> verifyOwnershipCodes,
        CancellationToken cancellationToken);
}
