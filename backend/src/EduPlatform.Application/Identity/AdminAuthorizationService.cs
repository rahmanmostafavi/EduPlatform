namespace EduPlatform.Application.Identity;

/// <summary>Evaluates current database-backed permissions so role revocation takes effect without waiting for token expiry.</summary>
public sealed class AdminAuthorizationService(IAdminAuthorizationRepository repository, TimeProvider? timeProvider = null)
{
    public async Task<IReadOnlyList<string>> GetPermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
        await repository.GetEffectivePermissionsAsync(adminAccountId, cancellationToken);

    public Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, CancellationToken cancellationToken) =>
        adminAccountId != Guid.Empty && sessionId != Guid.Empty
            ? repository.IsSessionActiveAsync(adminAccountId, sessionId, timeProvider?.GetUtcNow() ?? DateTimeOffset.UtcNow,
                TimeSpan.FromDays(30), cancellationToken)
            : Task.FromResult(false);

    public Task<bool> HasPermissionForActiveSessionAsync(
        Guid adminAccountId, Guid sessionId, string permissionCode, CancellationToken cancellationToken)
    {
        if (adminAccountId == Guid.Empty || sessionId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode))
            return Task.FromResult(false);

        return repository.HasPermissionForActiveSessionAsync(
            adminAccountId, sessionId, permissionCode.Trim().ToLowerInvariant(),
            timeProvider?.GetUtcNow() ?? DateTimeOffset.UtcNow, TimeSpan.FromDays(30), cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(Guid adminAccountId, string permissionCode, CancellationToken cancellationToken)
    {
        if (adminAccountId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode)) return false;
        var permissions = await repository.GetEffectivePermissionsAsync(adminAccountId, cancellationToken);
        return permissions.Contains("*", StringComparer.Ordinal) ||
               permissions.Contains(permissionCode.Trim().ToLowerInvariant(), StringComparer.Ordinal);
    }
}
