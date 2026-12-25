namespace EduPlatform.Application.Identity;

/// <summary>Evaluates current database-backed permissions so role revocation takes effect without waiting for token expiry.</summary>
public sealed class AdminAuthorizationService(IAdminAuthorizationRepository repository)
{
    public async Task<IReadOnlyList<string>> GetPermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
        await repository.GetEffectivePermissionsAsync(adminAccountId, cancellationToken);

    public async Task<bool> HasPermissionAsync(Guid adminAccountId, string permissionCode, CancellationToken cancellationToken)
    {
        if (adminAccountId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode)) return false;
        var permissions = await repository.GetEffectivePermissionsAsync(adminAccountId, cancellationToken);
        return permissions.Contains("*", StringComparer.Ordinal) ||
               permissions.Contains(permissionCode.Trim().ToLowerInvariant(), StringComparer.Ordinal);
    }
}
