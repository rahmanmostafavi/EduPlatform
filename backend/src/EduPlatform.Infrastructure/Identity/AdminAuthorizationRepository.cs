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
            x => x.NormalizedName == InitialRoleName && x.IsSystem, cancellationToken);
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
            AdminAccountRole.AssignInitialBootstrap(adminAccountId, role.Id, assignedAt), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<bool> IsSessionActiveAsync(
        Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit,
        CancellationToken cancellationToken) =>
        (from session in dbContext.AdminSessions
         join account in dbContext.AdminAccounts on session.AdminAccountId equals account.Id
         where session.Id == sessionId &&
               session.AdminAccountId == adminAccountId &&
               session.RevokedAt == null &&
               session.RefreshTokenExpiresAt > now &&
               session.LastActivityAt > now - inactivityLimit &&
               account.Status == AdminAccountStatus.Active
         select session.Id).AnyAsync(cancellationToken);

    public Task<bool> HasPermissionForActiveSessionAsync(
        Guid adminAccountId, Guid sessionId, string permissionCode, DateTimeOffset now,
        TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
        (from session in dbContext.AdminSessions
         join account in dbContext.AdminAccounts on session.AdminAccountId equals account.Id
         join assignment in dbContext.AdminAccountRoles on account.Id equals assignment.AdminAccountId
         join grant in dbContext.AdminRolePermissions on assignment.RoleId equals grant.RoleId
         where session.Id == sessionId &&
               session.AdminAccountId == adminAccountId &&
               session.RevokedAt == null &&
               session.RefreshTokenExpiresAt > now &&
               session.LastActivityAt > now - inactivityLimit &&
               account.Status == AdminAccountStatus.Active &&
               assignment.RevokedAt == null &&
               grant.RevokedAt == null &&
               (grant.PermissionCode == "*" || grant.PermissionCode == permissionCode)
         select grant.Id).AnyAsync(cancellationToken);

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
