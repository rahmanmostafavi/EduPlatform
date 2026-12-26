namespace EduPlatform.Application.Identity;

/// <summary>Reads effective administrator permissions and performs the controlled initial role assignment.</summary>
public interface IAdminAuthorizationRepository
{
    Task<bool> AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken);
    Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken);

    /// <summary>Checks session validity and permission in one storage operation when supported.</summary>
    async Task<bool> HasPermissionForActiveSessionAsync(
        Guid adminAccountId, Guid sessionId, string permissionCode, DateTimeOffset now,
        TimeSpan inactivityLimit, CancellationToken cancellationToken)
    {
        if (!await IsSessionActiveAsync(adminAccountId, sessionId, now, inactivityLimit, cancellationToken))
            return false;

        var permissions = await GetEffectivePermissionsAsync(adminAccountId, cancellationToken);
        return permissions.Contains("*", StringComparer.Ordinal) ||
               permissions.Contains(permissionCode, StringComparer.Ordinal);
    }
}
