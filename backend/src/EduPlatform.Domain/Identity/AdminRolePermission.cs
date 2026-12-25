namespace EduPlatform.Domain.Identity;

/// <summary>Permission grant attached to an administrator role.</summary>
public sealed class AdminRolePermission
{
    private AdminRolePermission() { }

    private AdminRolePermission(Guid roleId, string permissionCode, DateTimeOffset createdAt)
    {
        RoleId = roleId;
        PermissionCode = permissionCode;
        CreatedAt = createdAt;
    }

    public Guid RoleId { get; private set; }
    public string PermissionCode { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    public static AdminRolePermission Grant(Guid roleId, string permissionCode, DateTimeOffset now)
    {
        if (roleId == Guid.Empty) throw new ArgumentException("Role ID is required.", nameof(roleId));
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        return new AdminRolePermission(roleId, permissionCode.Trim().ToLowerInvariant(), now);
    }
}
