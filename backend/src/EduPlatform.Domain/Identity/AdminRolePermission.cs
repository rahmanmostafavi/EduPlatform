namespace EduPlatform.Domain.Identity;

/// <summary>Auditable permission grant attached to an administrator role.</summary>
public sealed class AdminRolePermission
{
    private AdminRolePermission() { }

    private AdminRolePermission(Guid id, Guid roleId, string permissionCode, DateTimeOffset grantedAt, Guid? grantedByAdminAccountId)
    {
        Id = id;
        RoleId = roleId;
        PermissionCode = permissionCode;
        GrantedAt = grantedAt;
        GrantedByAdminAccountId = grantedByAdminAccountId;
    }

    public Guid Id { get; private set; }
    public Guid RoleId { get; private set; }
    public string PermissionCode { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAt { get; private set; }
    public Guid? GrantedByAdminAccountId { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public static AdminRolePermission Grant(Guid roleId, string permissionCode, DateTimeOffset now, Guid? grantedByAdminAccountId = null)
    {
        if (roleId == Guid.Empty) throw new ArgumentException("Role ID is required.", nameof(roleId));
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        var normalizedPermissionCode = AdminPermission.Create(permissionCode, "Grant validation", now).Code;
        if (normalizedPermissionCode == "*")
            throw new ArgumentException("The wildcard permission is reserved for the initial SuperAdmin bootstrap.", nameof(permissionCode));
        if (grantedByAdminAccountId == Guid.Empty)
            throw new ArgumentException("Granting administrator ID cannot be empty.", nameof(grantedByAdminAccountId));
        return new AdminRolePermission(Guid.NewGuid(), roleId, normalizedPermissionCode, now, grantedByAdminAccountId);
    }

    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        RevokedAt = now;
    }

    public bool IsActive => RevokedAt is null;
}
