using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Checks that a JWT's student account and bound server-side session remain active.</summary>
public sealed class StudentSessionAuthorizationService(
    IStudentAccountRepository accountRepository,
    IStudentSessionRepository sessionRepository,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(30);

    public async Task<bool> IsSessionActiveAsync(
        Guid studentAccountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (studentAccountId == Guid.Empty || sessionId == Guid.Empty)
            return false;

        var account = await accountRepository.GetByIdAsync(studentAccountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
            return false;

        return await sessionRepository.IsActiveAsync(
            studentAccountId, sessionId, timeProvider.GetUtcNow(), InactivityLimit, cancellationToken);
    }
}
