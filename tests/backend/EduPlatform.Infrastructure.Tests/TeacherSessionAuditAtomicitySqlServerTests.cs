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

public sealed class TeacherSessionAuditAtomicitySqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task CreateRefreshAndLogoutRollbackWhenAuditInsertFails()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformTeacherAudit_{Guid.NewGuid():N}";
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

            var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
            var profile = TeacherProfile.Create(Guid.NewGuid(), "Atomicity integration teacher", now);
            var account = TeacherAccount.Create(profile.Id, $"+989{Random.Shared.Next(100000000, 999999999)}", now);
            account.VerifyPhone();

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.TeacherProfiles.Add(profile);
                seed.TeacherAccounts.Add(account);
                await seed.SaveChangesAsync();
                await CreateAuditFailureTrigger(seed, "teacher.session.created", 51003, "Injected teacher session creation audit failure.");
            }

            await using (var createFailure = new EduPlatformDbContext(options))
            {
                var service = CreateService(createFailure, now);
                var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.CreateAsync(account.Id, "audit-failure", CancellationToken.None));
                Assert.Equal(51003, Assert.IsType<SqlException>(failure.InnerException).Number);
            }

            await using (var verifyCreateRollback = new EduPlatformDbContext(options))
            {
                Assert.False(await verifyCreateRollback.TeacherSessions.AnyAsync(x => x.TeacherAccountId == account.Id));
                Assert.False(await verifyCreateRollback.SecurityAuditEvents.AnyAsync(x => x.AccountId == account.Id));
                await verifyCreateRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectTeacherSessionAudit]");
            }

            CreatedTeacherSession created;
            await using (var successfulCreate = new EduPlatformDbContext(options))
            {
                created = (await CreateService(successfulCreate, now)
                    .CreateAsync(account.Id, "atomicity-test", CancellationToken.None))!;
                Assert.NotNull(created);
            }

            var originalHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(created.RefreshToken)));
            await using (var seedRefreshTrigger = new EduPlatformDbContext(options))
                await CreateAuditFailureTrigger(seedRefreshTrigger, "teacher.session.refresh", 51005,
                    "Injected teacher session refresh audit failure.");

            await using (var refreshFailure = new EduPlatformDbContext(options))
            {
                var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    CreateService(refreshFailure, now).RotateAsync(created.RefreshToken, CancellationToken.None));
                Assert.Equal(51005, Assert.IsType<SqlException>(failure.InnerException).Number);
            }

            await using (var verifyRefreshRollback = new EduPlatformDbContext(options))
            {
                Assert.Equal(originalHash, await verifyRefreshRollback.TeacherSessions
                    .Where(x => x.TeacherAccountId == account.Id).Select(x => x.RefreshTokenHash).SingleAsync());
                Assert.False(await verifyRefreshRollback.ConsumedTeacherRefreshTokens
                    .AnyAsync(x => x.TeacherAccountId == account.Id));
                await verifyRefreshRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectTeacherSessionAudit]");
            }

            await using (var seedLogoutTrigger = new EduPlatformDbContext(options))
                await CreateAuditFailureTrigger(seedLogoutTrigger, "teacher.session.logout", 51004,
                    "Injected teacher session logout audit failure.");

            await using (var logoutFailure = new EduPlatformDbContext(options))
            {
                var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    CreateService(logoutFailure, now).RevokeByRefreshTokenAsync(created.RefreshToken, CancellationToken.None));
                Assert.Equal(51004, Assert.IsType<SqlException>(failure.InnerException).Number);
            }

            await using (var verifyLogoutRollback = new EduPlatformDbContext(options))
            {
                Assert.Null(await verifyLogoutRollback.TeacherSessions
                    .Where(x => x.TeacherAccountId == account.Id).Select(x => x.RevokedAt).SingleAsync());
                Assert.False(await verifyLogoutRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == account.Id && x.EventType == "teacher.session.logout"));
                await verifyLogoutRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectTeacherSessionAudit]");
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

    private static TeacherSessionService CreateService(EduPlatformDbContext context, DateTimeOffset now)
    {
        var transaction = new AdminIdentityTransaction(context);
        return new TeacherSessionService(
            new TeacherAccountRepository(context),
            new TeacherSessionRepository(context),
            new SecurityAuditRepository(context),
            new FixedTimeProvider(now),
            transaction);
    }

    private static Task CreateAuditFailureTrigger(
        EduPlatformDbContext context, string eventType, int errorNumber, string message)
    {
        var escapedEventType = eventType.Replace("'", "''", StringComparison.Ordinal);
        var escapedMessage = message.Replace("'", "''", StringComparison.Ordinal);
        return context.Database.ExecuteSqlRawAsync($"""
            CREATE OR ALTER TRIGGER [identity].[TR_TestRejectTeacherSessionAudit]
            ON [identity].[SecurityAuditEvents]
            AFTER INSERT
            AS
            BEGIN
                IF EXISTS (SELECT 1 FROM inserted WHERE [EventType] = '{escapedEventType}')
                    THROW {errorNumber}, '{escapedMessage}', 1;
            END
            """);
    }
}
