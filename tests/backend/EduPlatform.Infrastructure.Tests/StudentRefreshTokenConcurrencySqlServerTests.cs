using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentRefreshTokenConcurrencySqlServerTests
{
    private sealed class TwoPartyGate
    {
        private readonly TaskCompletionSource _released =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public async Task ArriveAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
                _released.TrySetResult();

            await _released.Task.WaitAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task ConcurrentUseOfSameRefreshTokenAllowsOnlyOneRotationAndCanRevokeFamily()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformStudentRefreshRace_{Guid.NewGuid():N}";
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
            var originalToken = "student-refresh-race-original";
            var originalHash = Hash(originalToken);
            var session = StudentSession.Create(account.Id, originalHash, now.AddMinutes(-1), now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            var gate = new TwoPartyGate();
            var attempts = await Task.WhenAll(
                RotateAsync("replacement-one"),
                RotateAsync("replacement-two"));

            Assert.Single(attempts, x => x);
            Assert.Single(attempts, x => !x);

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persisted = await verify.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                var history = await verify.ConsumedStudentRefreshTokens.AsNoTracking()
                    .Where(x => x.TokenHash == originalHash).ToListAsync();

                Assert.NotEqual(originalHash, persisted.RefreshTokenHash);
                Assert.Null(persisted.RevokedAt);
                Assert.Single(history);
                Assert.Equal(session.TokenFamilyId, history[0].TokenFamilyId);
                Assert.Single(await verify.SecurityAuditEvents.AsNoTracking()
                    .Where(x => x.EventType == "session.refresh" && x.SessionId == session.Id).ToListAsync());
            }

            // The application service revokes the family when the losing rotation returns false.
            await using (var revoke = new EduPlatformDbContext(options))
            {
                await new StudentSessionRepository(revoke)
                    .RevokeTokenFamilyAndAuditAsync(
                        session.TokenFamilyId,
                        now.AddSeconds(1),
                        SecurityAuditEvent.Create(
                            now.AddSeconds(1),
                            "session.refresh.reuse",
                            account.Id,
                            session.Id,
                            "denied",
                            "student"),
                        CancellationToken.None);
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persisted = await verify.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                Assert.NotNull(persisted.RevokedAt);
            }

            async Task<bool> RotateAsync(string replacement)
            {
                await using var context = new EduPlatformDbContext(options);
                var tracked = await context.StudentSessions.SingleAsync(x => x.Id == session.Id);
                await gate.ArriveAsync(CancellationToken.None);

                var replacementHash = Hash(replacement);
                tracked.RotateRefreshToken(
                    originalHash, replacementHash, now, TimeSpan.FromDays(30), TimeSpan.FromDays(30));
                var consumed = new ConsumedStudentRefreshToken(
                    originalHash, session.Id, session.TokenFamilyId, account.Id, now, now.AddDays(30));

                return await new StudentSessionRepository(context)
                    .RotateWithHistoryAndAuditAsync(
                        tracked,
                        consumed,
                        SecurityAuditEvent.Create(now, "session.refresh", account.Id, session.Id, "success", "student"),
                        CancellationToken.None);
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

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
