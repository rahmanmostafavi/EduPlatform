using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Out-of-band bootstrap operation; deliberately not exposed as an HTTP endpoint.</summary>
public sealed class AdminBootstrapService(
    IAdminAccountRepository accountRepository,
    IAdminPasswordHasher passwordHasher,
    TimeProvider timeProvider)
{
    public async Task<Guid> CreateInitialAdminAsync(string username, string password, CancellationToken cancellationToken)
    {
        if (!string.Equals(username?.Trim(), "admin", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The initial administrator username must be admin.", nameof(username));
        if (await accountRepository.AnyAsync(cancellationToken))
            throw new InvalidOperationException("Administrator bootstrap has already been completed.");

        var account = AdminAccount.Create("admin", passwordHasher.Hash(password), timeProvider.GetUtcNow());
        await accountRepository.AddAsync(account, cancellationToken);
        return account.Id;
    }
}
