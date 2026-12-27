using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class AdminRbacDomainTests
{
    [Fact]
    public void RoleUsesNormalizedUniqueLookupName()
    {
        var role = AdminRole.Create("ContentManager", "Manages learning content.", false, DateTimeOffset.UtcNow);
        Assert.Equal("ContentManager", role.Name);
        Assert.Equal("CONTENTMANAGER", role.NormalizedName);
        Assert.False(role.IsSystem);
    }

    [Theory]
    [InlineData("bad role")]
    [InlineData("x")]
    [InlineData("admin/root")]
    public void RoleRejectsInvalidNames(string name) =>
        Assert.Throws<ArgumentException>(() => AdminRole.Create(name, "Description", false, DateTimeOffset.UtcNow));

    [Fact]
    public void PermissionCodeIsNormalizedAndValidated()
    {
        var permission = AdminPermission.Create("Courses:Publish", "Publish courses.", DateTimeOffset.UtcNow);
        Assert.Equal("courses:publish", permission.Code);
        Assert.Equal("*", AdminPermission.Create("*", "Reserved system permission.", DateTimeOffset.UtcNow).Code);
    }

    [Theory]
    [InlineData("Courses Publish")]
    [InlineData("Upper Case")]
    [InlineData("invalid/permission")]
    public void PermissionRejectsUnsafeCodes(string code) =>
        Assert.Throws<ArgumentException>(() => AdminPermission.Create(code, "Description", DateTimeOffset.UtcNow));

    [Fact]
    public void OrdinaryRoleAssignmentRequiresAnActor()
    {
        Assert.Throws<ArgumentException>(() =>
            AdminAccountRole.Assign(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.Empty));
    }

    [Fact]
    public void InitialBootstrapAssignmentIsExplicitAndHasNoActor()
    {
        var assignment = AdminAccountRole.AssignInitialBootstrap(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        Assert.Null(assignment.AssignedByAdminAccountId);
        Assert.True(assignment.IsActive);
    }

    [Fact]
    public void RoleAssignmentCanBeRevokedWithoutLosingAssignmentAudit()
    {
        var adminId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var assignedAt = DateTimeOffset.UtcNow;
        var revokedAt = assignedAt.AddMinutes(5);
        var assignment = AdminAccountRole.Assign(adminId, roleId, assignedAt, actorId);
        Assert.True(assignment.IsActive);
        Assert.Equal(actorId, assignment.AssignedByAdminAccountId);
        assignment.Revoke(revokedAt);
        Assert.False(assignment.IsActive);
        Assert.Equal(adminId, assignment.AdminAccountId);
        Assert.Equal(roleId, assignment.RoleId);
        Assert.Equal(assignedAt, assignment.AssignedAt);
        Assert.Equal(revokedAt, assignment.RevokedAt);
    }

    [Theory]
    [InlineData("Courses Publish")]
    [InlineData("invalid/permission")]
    [InlineData("*")]
    public void PermissionGrantRejectsInvalidOrReservedCodes(string code) =>
        Assert.Throws<ArgumentException>(() => AdminRolePermission.Grant(Guid.NewGuid(), code, DateTimeOffset.UtcNow, Guid.NewGuid()));

    [Fact]
    public void PermissionGrantRequiresAnActor()
    {
        Assert.Throws<ArgumentException>(() =>
            AdminRolePermission.Grant(Guid.NewGuid(), "courses.publish", DateTimeOffset.UtcNow, Guid.Empty));
    }

    [Fact]
    public void PermissionGrantCanBeRevokedWithoutDeletingItsHistory()
    {
        var grant = AdminRolePermission.Grant(Guid.NewGuid(), "courses.publish", DateTimeOffset.UtcNow, Guid.NewGuid());
        var revokedAt = DateTimeOffset.UtcNow.AddMinutes(1);
        Assert.True(grant.IsActive);
        grant.Revoke(revokedAt);
        Assert.False(grant.IsActive);
        Assert.Equal(revokedAt, grant.RevokedAt);
    }
}
