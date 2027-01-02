using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentRefreshRotationAuditRollbackSqlServerTests
{
    [Fact]
    public async Task RefreshRotationAndConsumedTokenRollBackWhenAuditInsertFails()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformRefreshRollback_{Guid.NewGuid():N}";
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
            const string originalHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string replacementHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(
                account.Id, originalHash, now.AddMinutes(-5), now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();

                await setup.Database.ExecuteSqlRawAsync("""
                    CREATE TRIGGER [identity].[TR_SecurityAuditEvents_RejectInsert]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        THROW 51001, 'Simulated security-audit persistence failure.', 1;
                    END;
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var trackedSession = await context.StudentSessions.SingleAsync(x => x.Id == session.Id);
                var consumed = new ConsumedStudentRefreshToken(
                    originalHash, session.Id, session.TokenFamilyId, account.Id, now, session.RefreshTokenExpiresAt);

                trackedSession.RotateRefreshToken(
                    originalHash, replacementHash, now, TimeSpan.FromDays(30), TimeSpan.FromDays(30));

                var audit = SecurityAuditEvent.Create(
                    now, "session.refresh", account.Id, session.Id, "success", "student");
                var repository = new StudentSessionRepository(context);

                await Assert.ThrowsAsync<DbUpdateException>(() =>
                    repository.RotateWithHistoryAndAuditAsync(
                        trackedSession, consumed, audit, CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);
                Assert.Equal(originalHash, persisted.RefreshTokenHash);
                Assert.Equal(now.AddMinutes(-5), persisted.LastActivityAt);
                Assert.Equal(now.AddDays(30), persisted.RefreshTokenExpiresAt);
                Assert.Equal(0, await verification.ConsumedStudentRefreshTokens.AsNoTracking()
                    .CountAsync(x => x.TokenHash == originalHash));
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.refresh"));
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
