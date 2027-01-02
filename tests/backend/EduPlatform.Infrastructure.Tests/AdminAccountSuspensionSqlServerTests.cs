using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminAccountSuspensionSqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task SuspensionRevokesTargetSessionsAndAuditFailureRollsBackAccountAndSessionChanges()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformAdminSuspend_{Guid.NewGuid():N}";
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
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            var actor = CreateActiveAdmin($"suspend-actor-{Guid.NewGuid():N}", now);
            var successfulTarget = CreateActiveAdmin($"suspend-success-{Guid.NewGuid():N}", now);
            var failingTarget = CreateActiveAdmin($"suspend-fail-{Guid.NewGuid():N}", now);
            var actorSession = CreateSession(actor.Id, "actor-session", now);
            var successfulSessions = new[]
            {
                CreateSession(successfulTarget.Id, "success-device-1", now),
                CreateSession(successfulTarget.Id, "success-device-2", now)
            };
            var failingSession = CreateSession(failingTarget.Id, "failure-device", now);

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.AddRange(actor, successfulTarget, failingTarget);
                seed.AdminSessions.AddRange([actorSession, .. successfulSessions, failingSession]);
                await seed.SaveChangesAsync();
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var authorization = new AdminAuthorizationService(
                    new AdminAuthorizationRepository(context), new FixedTimeProvider(now));
                var service = new SuspendAdminAccountService(
                    accounts, sessions, audit, transaction, authorization, new FixedTimeProvider(now));

                Assert.True(await service.ExecuteAsync(
                    actor.Id, actorSession.Id, successfulTarget.Id,
                    "Approved security incident response", CancellationToken.None));
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedTarget = await verify.AdminAccounts.SingleAsync(x => x.Id == successfulTarget.Id);
                Assert.Equal(AdminAccountStatus.Suspended, persistedTarget.Status);
                var revoked = await verify.AdminSessions
                    .Where(x => x.AdminAccountId == successfulTarget.Id).ToListAsync();
                Assert.Equal(2, revoked.Count);
                Assert.All(revoked, session => Assert.NotNull(session.RevokedAt));
                var audit = await verify.SecurityAuditEvents.SingleAsync(x =>
                    x.EventType == "admin.account.suspended" &&
                    x.TargetAdminAccountId == successfulTarget.Id);
                Assert.Equal(actor.Id, audit.ActorAdminAccountId);
                Assert.Equal(actorSession.Id, audit.ActorSessionId);
                Assert.Equal("Approved security incident response", audit.Reason);
            }

            await using (var triggerContext = new EduPlatformDbContext(options))
            {
                await triggerContext.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectAdminSuspensionAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] = 'admin.account.suspended')
                        BEGIN
                            THROW 51001, 'Injected administrator suspension audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var authorization = new AdminAuthorizationService(
                    new AdminAuthorizationRepository(context), new FixedTimeProvider(now));
                var service = new SuspendAdminAccountService(
                    accounts, sessions, audit, transaction, authorization, new FixedTimeProvider(now));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.ExecuteAsync(actor.Id, actorSession.Id, failingTarget.Id,
                        "Audit failure rollback test", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51001, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedTarget = await verify.AdminAccounts.SingleAsync(x => x.Id == failingTarget.Id);
                Assert.Equal(AdminAccountStatus.Active, persistedTarget.Status);
                var persistedSession = await verify.AdminSessions.SingleAsync(x => x.Id == failingSession.Id);
                Assert.Null(persistedSession.RevokedAt);
                Assert.False(await verify.SecurityAuditEvents.AnyAsync(x =>
                    x.EventType == "admin.account.suspended" &&
                    x.TargetAdminAccountId == failingTarget.Id));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static AdminAccount CreateActiveAdmin(string username, DateTimeOffset now)
    {
        var account = AdminAccount.Create(username, "integration-password-hash", now);
        account.SetPendingTotpSecret("encrypted-integration-secret", now);
        account.EnableTotp(now);
        return account;
    }

    private static AdminSession CreateSession(Guid accountId, string label, DateTimeOffset now)
    {
        var token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(label)));
        return AdminSession.Create(accountId, token, now, now.AddDays(30), label);
    }
}
