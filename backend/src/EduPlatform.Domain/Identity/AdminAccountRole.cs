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

    public static AdminAccountRole Assign(Guid adminAccountId, Guid roleId, DateTimeOffset now, Guid? assignedByAdminAccountId)
    {
        if (adminAccountId == Guid.Empty || roleId == Guid.Empty)
            throw new ArgumentException("Administrator and role IDs are required.");
        if (assignedByAdminAccountId == Guid.Empty)
            throw new ArgumentException("Assigning administrator ID cannot be empty.", nameof(assignedByAdminAccountId));
        return new AdminAccountRole(Guid.NewGuid(), adminAccountId, roleId, now, assignedByAdminAccountId);
    }

    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        RevokedAt = now;
    }

    public bool IsActive => RevokedAt is null;
}
