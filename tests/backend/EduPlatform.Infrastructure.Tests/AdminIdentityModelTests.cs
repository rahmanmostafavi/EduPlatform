using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminIdentityModelTests
{
    private static readonly DbContextOptions<EduPlatformDbContext> Options =
        new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=localhost;Database=EduPlatformAdminModelTests;TrustServerCertificate=True")
            .Options;

    [Fact]
    public void AdminAccountHasUniqueNormalizedUsernameAndConcurrencyToken()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(AdminAccount));
        Assert.NotNull(entity);

        var usernameIndex = Assert.Single(entity!.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(AdminAccount.NormalizedUsername)]));
        Assert.True(usernameIndex.IsUnique);

        var rowVersion = entity.FindProperty(nameof(AdminAccount.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion!.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void AdminAccountMapsPersistentSignInLockoutState()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(AdminAccount));
        Assert.NotNull(entity);

        var attempts = entity!.FindProperty(nameof(AdminAccount.FailedSignInAttempts));
        Assert.NotNull(attempts);
        Assert.Equal(typeof(int), attempts!.ClrType);
        Assert.True(attempts.IsNullable is false);

        var lockedOutUntil = entity.FindProperty(nameof(AdminAccount.LockedOutUntil));
        Assert.NotNull(lockedOutUntil);
        Assert.Equal(typeof(DateTimeOffset?), lockedOutUntil!.ClrType);
    }

    [Fact]
    public void AdminSessionsAndRecoveryCodesHaveRestrictedAccountRelationships()
    {
        using var context = new EduPlatformDbContext(Options);

        foreach (var type in new[] { typeof(AdminSession), typeof(AdminRecoveryCode) })
        {
            var entity = context.Model.FindEntityType(type);
            Assert.NotNull(entity);
            var foreignKey = Assert.Single(entity!.GetForeignKeys(), key =>
                key.PrincipalEntityType.ClrType == typeof(AdminAccount));
            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        }
    }

    [Fact]
    public void AdminRbacModelHasUniqueNamesAndAuditedFilteredAssignments()
    {
        using var context = new EduPlatformDbContext(Options);

        var role = context.Model.FindEntityType(typeof(AdminRole));
        Assert.NotNull(role);
        var nameIndex = Assert.Single(role!.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(AdminRole.NormalizedName)]));
        Assert.True(nameIndex.IsUnique);

        var assignment = context.Model.FindEntityType(typeof(AdminAccountRole));
        Assert.NotNull(assignment);
        Assert.Equal(4, assignment!.GetForeignKeys().Count());
        Assert.All(assignment.GetForeignKeys(), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        var activeAssignmentIndex = Assert.Single(assignment.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(AdminAccountRole.AdminAccountId), nameof(AdminAccountRole.RoleId)]));
        Assert.True(activeAssignmentIndex.IsUnique);
        Assert.Equal("[RevokedAt] IS NULL", activeAssignmentIndex.GetFilter());

        var roleGrant = context.Model.FindEntityType(typeof(AdminRolePermission));
        Assert.NotNull(roleGrant);
        Assert.Equal(4, roleGrant!.GetForeignKeys().Count());
        Assert.All(roleGrant.GetForeignKeys(), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        var activeGrantIndex = Assert.Single(roleGrant.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(AdminRolePermission.RoleId), nameof(AdminRolePermission.PermissionCode)]));
        Assert.True(activeGrantIndex.IsUnique);
        Assert.Equal("[RevokedAt] IS NULL", activeGrantIndex.GetFilter());
    }

    [Fact]
    public void SecurityAuditEventsAreMappedWithIndexedQueryFields()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(SecurityAuditEvent));

        Assert.NotNull(entity);
        Assert.Equal("SecurityAuditEvents", entity!.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal(7, entity.GetIndexes().Count());
        Assert.Equal(4, entity.GetForeignKeys().Count());
        Assert.All(entity.GetForeignKeys(), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        Assert.Equal(300, entity.FindProperty(nameof(SecurityAuditEvent.Reason))!.GetMaxLength());
        Assert.Equal(80, entity.FindProperty(nameof(SecurityAuditEvent.Operation))!.GetMaxLength());
        Assert.Equal(80, entity.FindProperty(nameof(SecurityAuditEvent.ResourceType))!.GetMaxLength());
        Assert.Equal(typeof(Guid?), entity.FindProperty(nameof(SecurityAuditEvent.TargetRoleId))!.ClrType);
        Assert.Equal(80, entity.FindProperty(nameof(SecurityAuditEvent.EventType))!.GetMaxLength());
        Assert.Equal(40, entity.FindProperty(nameof(SecurityAuditEvent.Outcome))!.GetMaxLength());
        Assert.Equal(80, entity.FindProperty(nameof(SecurityAuditEvent.Source))!.GetMaxLength());

        var account = context.Model.FindEntityType(typeof(AdminAccount));
        Assert.NotNull(account);
        Assert.Equal(typeof(long?), account!.FindProperty(nameof(AdminAccount.LastTotpAcceptedStep))!.ClrType);
        var recoveryHandleHash = account.FindProperty(nameof(AdminAccount.TotpReplacementRecoveryHandleHash));
        Assert.NotNull(recoveryHandleHash);
        Assert.Equal(64, recoveryHandleHash!.GetMaxLength());
        Assert.False(recoveryHandleHash.IsUnicode());
    }

    [Fact]
    public void AdminMigrationsAreRegisteredInOrder()
    {
        using var context = new EduPlatformDbContext(Options);
        var migrations = context.Database.GetMigrations().ToArray();

        Assert.Contains("202612250006_InitialAdminIdentity", migrations);
        Assert.Contains("202612250007_InitialAdminRbac", migrations);
        Assert.Contains("202612250008_InitialSecurityAuditEvents", migrations);
        Assert.Contains("202612250009_PreventAdminTotpReplay", migrations);
        Assert.Contains("202612260010_AddAdminTotpReplacementChallenge", migrations);
        Assert.Contains("202612270011_AddAdminSignInLockout", migrations);
        Assert.Contains("202612270012_AddStructuredRbacAuditAttribution", migrations);
        Assert.Contains("202612270013_AddStructuredRbacAuditRoleTarget", migrations);
        Assert.Contains("202612280001_AddAdminMfaRecoveryHandle", migrations);
        Assert.True(Array.IndexOf(migrations, "202612250005_InitialConsumedTeacherRefreshTokens") <
                    Array.IndexOf(migrations, "202612250006_InitialAdminIdentity"));
        Assert.True(Array.IndexOf(migrations, "202612250006_InitialAdminIdentity") <
                    Array.IndexOf(migrations, "202612250007_InitialAdminRbac"));
        Assert.True(Array.IndexOf(migrations, "202612250007_InitialAdminRbac") <
                    Array.IndexOf(migrations, "202612250008_InitialSecurityAuditEvents"));
        Assert.True(Array.IndexOf(migrations, "202612250008_InitialSecurityAuditEvents") <
                    Array.IndexOf(migrations, "202612250009_PreventAdminTotpReplay"));
        Assert.True(Array.IndexOf(migrations, "202612250009_PreventAdminTotpReplay") <
                    Array.IndexOf(migrations, "202612260010_AddAdminTotpReplacementChallenge"));
        Assert.True(Array.IndexOf(migrations, "202612260010_AddAdminTotpReplacementChallenge") <
                    Array.IndexOf(migrations, "202612270011_AddAdminSignInLockout"));
        Assert.True(Array.IndexOf(migrations, "202612270011_AddAdminSignInLockout") <
                    Array.IndexOf(migrations, "202612270012_AddStructuredRbacAuditAttribution"));
        Assert.True(Array.IndexOf(migrations, "202612270012_AddStructuredRbacAuditAttribution") <
                    Array.IndexOf(migrations, "202612270013_AddStructuredRbacAuditRoleTarget"));
        Assert.True(Array.IndexOf(migrations, "202612270013_AddStructuredRbacAuditRoleTarget") <
                    Array.IndexOf(migrations, "202612280001_AddAdminMfaRecoveryHandle"));
    }
}
