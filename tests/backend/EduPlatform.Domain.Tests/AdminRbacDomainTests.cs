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
    public void RoleAssignmentRevocationRequiresActorAndReasonAndPreservesHistory()
    {
        var adminId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var revokedBy = Guid.NewGuid();
        var assignedAt = DateTimeOffset.UtcNow;
        var revokedAt = assignedAt.AddMinutes(5);
        var assignment = AdminAccountRole.Assign(adminId, roleId, assignedAt, actorId);

        Assert.Throws<ArgumentException>(() => assignment.Revoke(revokedAt, Guid.Empty, "Policy change"));
        Assert.Throws<ArgumentException>(() => assignment.Revoke(revokedAt, revokedBy, " "));
        assignment.Revoke(revokedAt, revokedBy, "  Access review  ");

        Assert.False(assignment.IsActive);
        Assert.Equal(adminId, assignment.AdminAccountId);
        Assert.Equal(roleId, assignment.RoleId);
        Assert.Equal(assignedAt, assignment.AssignedAt);
        Assert.Equal(actorId, assignment.AssignedByAdminAccountId);
        Assert.Equal(revokedAt, assignment.RevokedAt);
        Assert.Equal(revokedBy, assignment.RevokedByAdminAccountId);
        Assert.Equal("Access review", assignment.RevocationReason);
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
    public void PermissionGrantRevocationRequiresActorAndReasonAndPreservesHistory()
    {
        var grant = AdminRolePermission.Grant(Guid.NewGuid(), "courses.publish", DateTimeOffset.UtcNow, Guid.NewGuid());
        var revokedAt = DateTimeOffset.UtcNow.AddMinutes(1);
        var revokedBy = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => grant.Revoke(revokedAt, Guid.Empty, "Retired"));
        Assert.Throws<ArgumentException>(() => grant.Revoke(revokedAt, revokedBy, ""));
        grant.Revoke(revokedAt, revokedBy, "Permission retired");

        Assert.False(grant.IsActive);
        Assert.Equal(revokedAt, grant.RevokedAt);
        Assert.Equal(revokedBy, grant.RevokedByAdminAccountId);
        Assert.Equal("Permission retired", grant.RevocationReason);
    }

    [Fact]
    public void StructuredRbacAuditRequiresCompleteAttributionAndNormalizesText()
    {
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var resourceId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;

        var audit = SecurityAuditEvent.CreateRbac(
            occurredAt, actorId, sessionId, targetId, null, " role.assignment.revoke ",
            " admin-account-role-assignment ", resourceId, "  Access review  ",
            correlationId, "success", "  admin-api  ");

        Assert.Equal("rbac.mutation", audit.EventType);
        Assert.Equal(actorId, audit.ActorAdminAccountId);
        Assert.Equal(sessionId, audit.ActorSessionId);
        Assert.Equal(targetId, audit.TargetAdminAccountId);
        Assert.Null(audit.TargetRoleId);
        Assert.Equal("role.assignment.revoke", audit.Operation);
        Assert.Equal("admin-account-role-assignment", audit.ResourceType);
        Assert.Equal(resourceId, audit.ResourceId);
        Assert.Equal("Access review", audit.Reason);
        Assert.Equal(correlationId, audit.CorrelationId);
        Assert.Equal("success", audit.Outcome);
        Assert.Equal("admin-api", audit.Source);
    }

    [Fact]
    public void StructuredPermissionAuditTargetsRoleInsteadOfAdministrator()
    {
        var actorId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var grantId = Guid.NewGuid();

        var audit = SecurityAuditEvent.CreateRbac(
            DateTimeOffset.UtcNow, actorId, null, null, roleId,
            "permission.grant", "admin-role-permission", grantId,
            "Approved permission grant", Guid.NewGuid(), "success");

        Assert.Null(audit.TargetAdminAccountId);
        Assert.Equal(roleId, audit.TargetRoleId);
        Assert.Equal(grantId, audit.ResourceId);
    }

    [Fact]
    public void StructuredRbacAuditRejectsMissingIdentityAndReason()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, Guid.Empty, null, id, null, "role.assignment.grant", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, Guid.Empty, id, null, "role.assignment.grant", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, Guid.Empty, null, "role.assignment.grant", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "role.assignment.grant", "admin-account-role-assignment",
            id, " ", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "role.assignment.grant", "admin-account-role-assignment",
            id, "reason", Guid.Empty, "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, Guid.NewGuid(), "role.assignment.grant", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, null, null, "permission.grant", "admin-role-permission",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "permission.grant", "admin-role-permission",
            id, "reason", Guid.NewGuid(), "success"));
    }

    [Fact]
    public void StructuredRbacAuditEnforcesStorageLengthsAndAllowLists()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentOutOfRangeException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, new string('o', 81), "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentOutOfRangeException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "role.assignment.grant", "admin-account-role-assignment",
            id, new string('r', 301), Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "arbitrary.operation", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, null, id, "permission.grant", "arbitrary-resource",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, null, id, "permission.grant", "admin-role-permission",
            id, "reason", Guid.NewGuid(), "unknown-outcome"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, id, null, "role.assignment.grant", "admin-role-permission",
            id, "reason", Guid.NewGuid(), "success"));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.CreateRbac(
            now, id, null, null, id, "permission.grant", "admin-account-role-assignment",
            id, "reason", Guid.NewGuid(), "success"));
    }

    [Theory]
    [InlineData(true, "admin.course.offer.created", "admin.course.offer.create")]
    [InlineData(false, "admin.course.offer.updated", "admin.course.offer.update")]
    public void CourseOfferAuditRecordsExplicitAdministratorActorAndResource(
        bool created, string expectedEvent, string expectedOperation)
    {
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var courseId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;

        var audit = SecurityAuditEvent.CreateAdminCourseOfferMutation(
            occurredAt, actorId, sessionId, courseId, created);

        Assert.Equal(expectedEvent, audit.EventType);
        Assert.Equal(expectedOperation, audit.Operation);
        Assert.Equal(actorId, audit.ActorAdminAccountId);
        Assert.Equal(sessionId, audit.ActorSessionId);
        Assert.Equal(courseId, audit.ResourceId);
        Assert.Equal("course-offer", audit.ResourceType);
        Assert.Equal("success", audit.Outcome);
        Assert.Equal("admin", audit.Source);
        Assert.False(string.IsNullOrWhiteSpace(audit.Reason));
    }

    [Fact]
    public void CourseOfferAuditRejectsMissingActorSessionOrCourse()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() =>
            SecurityAuditEvent.CreateAdminCourseOfferMutation(now, Guid.Empty, id, id, true));
        Assert.Throws<ArgumentException>(() =>
            SecurityAuditEvent.CreateAdminCourseOfferMutation(now, id, Guid.Empty, id, true));
        Assert.Throws<ArgumentException>(() =>
            SecurityAuditEvent.CreateAdminCourseOfferMutation(now, id, id, Guid.Empty, true));
    }

}
