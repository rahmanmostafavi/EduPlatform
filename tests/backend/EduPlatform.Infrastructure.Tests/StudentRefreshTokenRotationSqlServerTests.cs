using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentRefreshTokenRotationSqlServerTests
{
    [Fact]
    public async Task RotationAndConsumedTokenHistoryAreAtomicInSqlServer()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return;

        var databaseName = $"EduPlatformStudentRefresh_{Guid.NewGuid():N}";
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
            var oldHash = Hash("old-refresh-token");
            var replacementHash = Hash("replacement-refresh-token");
            var session = StudentSession.Create(account.Id, oldHash, now.AddMinutes(-1), now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            await using (var rotationContext = new EduPlatformDbContext(options))
            {
                var trackedSession = await rotationContext.StudentSessions.SingleAsync(x => x.Id == session.Id);
                trackedSession.RotateRefreshToken(oldHash, replacementHash, now, TimeSpan.FromDays(30), TimeSpan.FromDays(30));
                var consumed = new ConsumedStudentRefreshToken(
                    oldHash, session.Id, session.TokenFamilyId, account.Id, now, now.AddDays(30));

                var repository = new StudentSessionRepository(rotationContext);
                Assert.True(await repository.RotateWithHistoryAndAuditAsync(
                    trackedSession,
                    consumed,
                    SecurityAuditEvent.Create(now, "session.refresh", account.Id, session.Id, "success", "student"),
                    CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                var history = await verification.ConsumedStudentRefreshTokens.AsNoTracking()
                    .SingleAsync(x => x.TokenHash == oldHash);

                Assert.Equal(replacementHash, persisted.RefreshTokenHash);
                Assert.Equal(now.AddDays(30), persisted.RefreshTokenExpiresAt);
                Assert.Equal(oldHash, history.TokenHash);
                Assert.Equal(session.TokenFamilyId, history.TokenFamilyId);
                var audit = await verification.SecurityAuditEvents.AsNoTracking()
                    .SingleAsync(x => x.EventType == "session.refresh" && x.SessionId == session.Id);
                Assert.Equal("success", audit.Outcome);
            }

            // A duplicate consumed-token record must reject a second rotation without
            // persisting the in-memory session mutation.
            var secondReplacementHash = Hash("second-replacement-refresh-token");
            await using (var duplicateContext = new EduPlatformDbContext(options))
            {
                var trackedSession = await duplicateContext.StudentSessions.SingleAsync(x => x.Id == session.Id);
                trackedSession.RotateRefreshToken(replacementHash, secondReplacementHash, now.AddMinutes(1), TimeSpan.FromDays(30), TimeSpan.FromDays(30));
                var duplicateHistory = new ConsumedStudentRefreshToken(
                    oldHash, session.Id, session.TokenFamilyId, account.Id, now.AddMinutes(1), now.AddDays(30));

                var repository = new StudentSessionRepository(duplicateContext);
                Assert.False(await repository.RotateWithHistoryAndAuditAsync(
                    trackedSession,
                    duplicateHistory,
                    SecurityAuditEvent.Create(now.AddMinutes(1), "session.refresh", account.Id, session.Id, "success", "student"),
                    CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                Assert.Equal(replacementHash, persisted.RefreshTokenHash);
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
