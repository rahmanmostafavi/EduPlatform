namespace EduPlatform.Application.Identity;

/// <summary>Reads effective administrator permissions and performs the controlled initial role assignment.</summary>
public interface IAdminAuthorizationRepository
{
    Task AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken);
}
