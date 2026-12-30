using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentSessionRevocationSqlServerTests
{
    [Fact]
    public Task SingleSessionRevocationRollsBackWhenAuditInsertFails() =>
        AssertRevocationRollsBackAsync(revokeFamily: false);

    [Fact]
    public Task TokenFamilyRevocationRollsBackWhenAuditInsertFails() =>
        AssertRevocationRollsBackAsync(revokeFamily: true);

    private static async Task AssertRevocationRollsBackAsync(bool revokeFamily)
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformSessionRevoke_{Guid.NewGuid():N}";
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
            var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(
                account.Id,
                new string('a', 64),
                now.AddMinutes(-1),
                now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();

                // Force the audit INSERT to fail inside SaveChanges' SQL transaction.
                await setup.Database.ExecuteSqlRawAsync("""
                    CREATE TRIGGER [identity].[TR_SecurityAuditEvents_RejectInsert]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        THROW 51000, 'Simulated security-audit persistence failure.', 1;
                    END;
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var eventType = revokeFamily ? "session.family.revoked.test" : "session.revoked.test";
                var audit = SecurityAuditEvent.Create(
                    now, eventType, account.Id, session.Id, "success", "student");
                var repository = new StudentSessionRepository(context);

                if (revokeFamily)
                {
                    await Assert.ThrowsAsync<DbUpdateException>(() =>
                        repository.RevokeTokenFamilyAndAuditAsync(
                            session.TokenFamilyId, now, audit, CancellationToken.None));
                }
                else
                {
                    await Assert.ThrowsAsync<DbUpdateException>(() =>
                        repository.RevokeAndAuditAsync(session.Id, now, audit, CancellationToken.None));
                }
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);
                Assert.Null(persisted.RevokedAt);

                var expectedEventType = revokeFamily
                    ? "session.family.revoked.test"
                    : "session.revoked.test";
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == expectedEventType));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
