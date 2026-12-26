using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminAuthorizationRepository(EduPlatformDbContext dbContext) : IAdminAuthorizationRepository
{
    private const string InitialRoleName = "SUPERADMIN";

    public async Task<bool> AssignInitialSuperAdminAsync(
        Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken)
    {
        var role = await dbContext.AdminRoles.SingleAsync(
            x => x.NormalizedName == InitialRoleName, cancellationToken);
        var existing = await dbContext.AdminAccountRoles.SingleOrDefaultAsync(
            x => x.AdminAccountId == adminAccountId && x.RoleId == role.Id && x.RevokedAt == null,
            cancellationToken);
        if (existing is not null) return false;

        var hasRevokedAssignment = await dbContext.AdminAccountRoles.AnyAsync(
            x => x.AdminAccountId == adminAccountId && x.RoleId == role.Id && x.RevokedAt != null,
            cancellationToken);
        if (hasRevokedAssignment)
            throw new InvalidOperationException("The initial SuperAdmin role assignment was revoked and requires a separately authorized recovery procedure.");

        await dbContext.AdminAccountRoles.AddAsync(
            AdminAccountRole.Assign(adminAccountId, role.Id, assignedAt, null), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<bool> IsSessionActiveAsync(
        Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit,
        CancellationToken cancellationToken) =>
        dbContext.AdminSessions.AnyAsync(
            x => x.Id == sessionId &&
                 x.AdminAccountId == adminAccountId &&
                 x.RevokedAt == null &&
                 x.RefreshTokenExpiresAt > now &&
                 x.LastActivityAt > now - inactivityLimit,
            cancellationToken);

    public async Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(
        Guid adminAccountId, CancellationToken cancellationToken)
    {
        if (adminAccountId == Guid.Empty) return [];

        var isActive = await dbContext.AdminAccounts.AnyAsync(
            x => x.Id == adminAccountId && x.Status == AdminAccountStatus.Active, cancellationToken);
        if (!isActive) return [];

        return await (
            from assignment in dbContext.AdminAccountRoles
            join grant in dbContext.AdminRolePermissions on assignment.RoleId equals grant.RoleId
            where assignment.AdminAccountId == adminAccountId &&
                  assignment.RevokedAt == null &&
                  grant.RevokedAt == null
            select grant.PermissionCode)
            .Distinct()
            .OrderBy(code => code)
            .ToListAsync(cancellationToken);
    }
}
