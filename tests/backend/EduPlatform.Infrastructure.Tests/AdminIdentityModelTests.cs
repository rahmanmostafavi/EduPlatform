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

        var usernameIndex = Assert.Single(entity!.GetIndexes().Where(index =>
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(AdminAccount.NormalizedUsername)])));
        Assert.True(usernameIndex.IsUnique);

        var rowVersion = entity.FindProperty(nameof(AdminAccount.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion!.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void AdminSessionsAndRecoveryCodesHaveRestrictedAccountRelationships()
    {
        using var context = new EduPlatformDbContext(Options);

        foreach (var type in new[] { typeof(AdminSession), typeof(AdminRecoveryCode) })
        {
            var entity = context.Model.FindEntityType(type);
            Assert.NotNull(entity);
            var foreignKey = Assert.Single(entity!.GetForeignKeys().Where(key =>
                key.PrincipalEntityType.ClrType == typeof(AdminAccount)));
            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        }
    }

    [Fact]
    public void AdminIdentityMigrationIsRegisteredAfterTeacherIdentityMigrations()
    {
        using var context = new EduPlatformDbContext(Options);
        var migrations = context.Database.GetMigrations().ToArray();

        Assert.Contains("202612250006_InitialAdminIdentity", migrations);
        Assert.True(Array.IndexOf(migrations, "202612250005_InitialConsumedTeacherRefreshTokens") <
                    Array.IndexOf(migrations, "202612250006_InitialAdminIdentity"));
    }
}
