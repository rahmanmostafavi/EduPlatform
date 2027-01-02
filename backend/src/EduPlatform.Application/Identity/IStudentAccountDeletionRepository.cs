namespace EduPlatform.Application.Identity;

/// <summary>Atomic persistence boundary for student account deletion.</summary>
public interface IStudentAccountDeletionRepository
{
    Task<bool> ConfirmDeletionAsync(Guid accountId, string expectedPhoneNumberE164, DateTimeOffset deletedAt,
        Func<CancellationToken, Task<bool>> verifyDeletionCode, CancellationToken cancellationToken);
}
