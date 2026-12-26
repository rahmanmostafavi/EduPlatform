using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminSqlServerMigrationTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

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

                var identityTransaction = new AdminIdentityTransaction(context);
                await identityTransaction.ExecuteAsync(
                    async ct =>
                    {
                        var outerTransaction = context.Database.CurrentTransaction;
                        Assert.NotNull(outerTransaction);
                        var nestedResult = await identityTransaction.ExecuteAsync(
                            _ => Task.FromResult(true),
                            _ => false,
                            ct);
                        Assert.True(nestedResult);
                        Assert.Same(outerTransaction, context.Database.CurrentTransaction);
                        return nestedResult;
                    },
                    result => result,
                    CancellationToken.None);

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

            // Force SQL Server to reject refresh/logout audit inserts. The enclosing identity
            // transaction must roll back the preceding session/token mutations as well.
            var rawRefreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            var refreshTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken)));
            var sessionNow = DateTimeOffset.UtcNow;
            var adminSession = AdminSession.Create(
                account.Id, refreshTokenHash, sessionNow, sessionNow.AddDays(30), "sqlserver-integration");
            await using (var seedSession = new EduPlatformDbContext(options))
            {
                seedSession.AdminSessions.Add(adminSession);
                await seedSession.SaveChangesAsync();
                await seedSession.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectAdminSessionAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] IN ('admin.session.created', 'admin.session.refresh', 'admin.session.logout'))
                        BEGIN
                            THROW 51000, 'Injected audit failure for integration test.', 1;
                        END
                    END
                    """);
            }

            var sessionsBeforeFailedCreate = 0;
            await using (var countBefore = new EduPlatformDbContext(options))
            {
                sessionsBeforeFailedCreate = await countBefore.AdminSessions.CountAsync(x => x.AdminAccountId == account.Id);
            }

            await using (var createContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(createContext),
                    new AdminSessionRepository(createContext),
                    new SecurityAuditRepository(createContext),
                    new AdminIdentityTransaction(createContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.CreateAsync(account.Id, "sqlserver-create-rollback", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyCreate = new EduPlatformDbContext(options))
            {
                Assert.Equal(
                    sessionsBeforeFailedCreate,
                    await verifyCreate.AdminSessions.CountAsync(x => x.AdminAccountId == account.Id));
            }

            await using (var refreshContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(refreshContext),
                    new AdminSessionRepository(refreshContext),
                    new SecurityAuditRepository(refreshContext),
                    new AdminIdentityTransaction(refreshContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.RotateAsync(rawRefreshToken, CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyRefresh = new EduPlatformDbContext(options))
            {
                var persistedSession = await verifyRefresh.AdminSessions.SingleAsync(x => x.Id == adminSession.Id);
                Assert.Equal(refreshTokenHash, persistedSession.RefreshTokenHash);
                Assert.Null(persistedSession.RevokedAt);
                Assert.False(await verifyRefresh.ConsumedAdminRefreshTokens.AnyAsync(x => x.TokenHash == refreshTokenHash));
            }

            await using (var logoutContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(logoutContext),
                    new AdminSessionRepository(logoutContext),
                    new SecurityAuditRepository(logoutContext),
                    new AdminIdentityTransaction(logoutContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.RevokeByRefreshTokenAsync(rawRefreshToken, CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyLogout = new EduPlatformDbContext(options))
            {
                var persistedSession = await verifyLogout.AdminSessions.SingleAsync(x => x.Id == adminSession.Id);
                Assert.Null(persistedSession.RevokedAt);
                Assert.Equal(refreshTokenHash, persistedSession.RefreshTokenHash);
            }

            await using (var cleanup = new EduPlatformDbContext(options))
            {
                await cleanup.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectAdminSessionAudit]");
            }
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
