using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Identity;

public sealed class AdminAuthorizationRepository(EduPlatformDbContext dbContext) : IAdminAuthorizationRepository
{
    private const string InitialRoleName = "SUPERADMIN";

    public async Task AssignInitialSuperAdminAsync(
        Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken)
    {
        var role = await dbContext.AdminRoles.SingleAsync(
            x => x.NormalizedName == InitialRoleName, cancellationToken);
        var existing = await dbContext.AdminAccountRoles.SingleOrDefaultAsync(
            x => x.AdminAccountId == adminAccountId && x.RoleId == role.Id, cancellationToken);
        if (existing is not null)
        {
            if (!existing.IsActive)
                throw new InvalidOperationException("The initial SuperAdmin role assignment has been revoked and cannot be silently restored.");
            return;
        }

        await dbContext.AdminAccountRoles.AddAsync(
            AdminAccountRole.Assign(adminAccountId, role.Id, assignedAt, null), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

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
            where assignment.AdminAccountId == adminAccountId && assignment.RevokedAt == null
            select grant.PermissionCode)
            .Distinct()
            .OrderBy(code => code)
            .ToListAsync(cancellationToken);
    }
}
