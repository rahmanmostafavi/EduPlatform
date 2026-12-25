using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminSqlServerMigrationTests
{
    [Fact]
    public async Task AllMigrationsApplyAndSqlServerEnforcesAuditAndTotpReplayProtection()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return; // The dedicated SQL Server CI job supplies this connection string.

        var databaseName = $"EduPlatformMigration_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var context = new EduPlatformDbContext(options))
            {
                await context.Database.MigrateAsync();
                var applied = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("202612250006_InitialAdminIdentity", applied);
                Assert.Contains("202612250007_InitialAdminRbac", applied);
                Assert.Contains("202612250008_InitialSecurityAuditEvents", applied);
                Assert.Contains("202612250009_PreventAdminTotpReplay", applied);

                var tableCount = await context.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'identity' AND TABLE_NAME IN ('AdminAccounts', 'AdminSessions', 'AdminRoles', 'SecurityAuditEvents')")
                    .SingleAsync();
                Assert.Equal(4, tableCount);

                // Roll back the complete schema to the initial database state, then re-apply every migration.
                // Using EF Core's documented initial-database target avoids relying on migration-name lookup.
                var migrator = context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
                await migrator.MigrateAsync("0");
                await migrator.MigrateAsync();
                var reapplied = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("202612250009_PreventAdminTotpReplay", reapplied);

                context.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
                    DateTimeOffset.UtcNow, "integration.audit.insert", null, null, "success", "sqlserver-test"));
                await context.SaveChangesAsync();

                await Assert.ThrowsAsync<SqlException>(() =>
                    context.Database.ExecuteSqlRawAsync(
                        "UPDATE [identity].[SecurityAuditEvents] SET [Outcome] = 'tampered'"));
                await Assert.ThrowsAsync<SqlException>(() =>
                    context.Database.ExecuteSqlRawAsync(
                        "DELETE FROM [identity].[SecurityAuditEvents]"));
            }

            var now = DateTimeOffset.UtcNow;
            var account = AdminAccount.Create($"sqltest-{Guid.NewGuid():N}", "integration-test-hash", now);
            account.SetPendingTotpSecret("encrypted-integration-secret", now);
            account.EnableTotp(now);
            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                await seed.SaveChangesAsync();
            }

            await using var firstContext = new EduPlatformDbContext(options);
            await using var secondContext = new EduPlatformDbContext(options);
            var firstRepository = new AdminAccountRepository(firstContext);
            var secondRepository = new AdminAccountRepository(secondContext);
            var attempts = await Task.WhenAll(
                firstRepository.TryConsumeTotpStepAsync(account.Id, 123456, now, CancellationToken.None),
                secondRepository.TryConsumeTotpStepAsync(account.Id, 123456, now, CancellationToken.None));

            Assert.Single(attempts, accepted => accepted);
            Assert.Single(attempts, accepted => !accepted);
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
