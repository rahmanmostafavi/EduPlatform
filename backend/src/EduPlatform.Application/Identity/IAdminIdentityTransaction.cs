namespace EduPlatform.Application.Identity;

/// <summary>Runs a coordinated identity operation in one database transaction.</summary>
public interface IAdminIdentityTransaction : IIdentityTransaction
{
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<T, bool> shouldCommit,
        CancellationToken cancellationToken);
}
