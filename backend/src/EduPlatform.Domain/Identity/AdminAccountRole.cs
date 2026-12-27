namespace EduPlatform.Domain.Identity;

/// <summary>Auditable, repeatable assignment history for a role on an administrator account.</summary>
public sealed class AdminAccountRole
{
    private AdminAccountRole() { }

    private AdminAccountRole(Guid id, Guid adminAccountId, Guid roleId, DateTimeOffset assignedAt, Guid? assignedByAdminAccountId)
    {
        Id = id;
        AdminAccountId = adminAccountId;
        RoleId = roleId;
        AssignedAt = assignedAt;
        AssignedByAdminAccountId = assignedByAdminAccountId;
    }

    public Guid Id { get; private set; }
    public Guid AdminAccountId { get; private set; }
    public Guid RoleId { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
    public Guid? AssignedByAdminAccountId { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedByAdminAccountId { get; private set; }
    public string? RevocationReason { get; private set; }

    /// <summary>Creates an ordinary role assignment and requires an identifiable administrator actor.</summary>
    public static AdminAccountRole Assign(Guid adminAccountId, Guid roleId, DateTimeOffset now, Guid assignedByAdminAccountId)
    {
        if (adminAccountId == Guid.Empty || roleId == Guid.Empty)
            throw new ArgumentException("Administrator and role IDs are required.");
        if (assignedByAdminAccountId == Guid.Empty)
            throw new ArgumentException("Assigning administrator ID is required.", nameof(assignedByAdminAccountId));
        return new AdminAccountRole(Guid.NewGuid(), adminAccountId, roleId, now, assignedByAdminAccountId);
    }

    /// <summary>Creates the sole actor-less assignment shape permitted for the out-of-band first-admin bootstrap.</summary>
    public static AdminAccountRole AssignInitialBootstrap(Guid adminAccountId, Guid superAdminRoleId, DateTimeOffset now)
    {
        if (adminAccountId == Guid.Empty || superAdminRoleId == Guid.Empty)
            throw new ArgumentException("Administrator and SuperAdmin role IDs are required.");
        return new AdminAccountRole(Guid.NewGuid(), adminAccountId, superAdminRoleId, now, null);
    }

    public void Revoke(DateTimeOffset now, Guid revokedByAdminAccountId, string reason)
    {
        if (revokedByAdminAccountId == Guid.Empty)
            throw new ArgumentException("Revoking administrator ID is required.", nameof(revokedByAdminAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var normalizedReason = reason.Trim();
        if (normalizedReason.Length > 300)
            throw new ArgumentOutOfRangeException(nameof(reason), "Revocation reason cannot exceed 300 characters.");
        if (RevokedAt is not null) return;

        RevokedAt = now;
        RevokedByAdminAccountId = revokedByAdminAccountId;
        RevocationReason = normalizedReason;
    }

    public bool IsActive => RevokedAt is null;
}
