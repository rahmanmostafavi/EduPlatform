using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentRefreshTokenRecoverySqlServerTests
{
    [Fact]
    public async Task LostResponseRetryReturnsSameReplacementAndDifferentRequestIdRevokesFamily()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformStudentRefreshRecovery_{Guid.NewGuid():N}";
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
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
            const string originalToken = "student-refresh-token-lost-response";
            var originalHash = Hash(originalToken);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(account.Id, originalHash, now.AddMinutes(-1), now.AddDays(30));
            var requestId = Guid.NewGuid();
            var keyId = "student-test-v1";
            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StudentSecurity:RefreshRecovery:ActiveKeyId"] = keyId,
                [$"StudentSecurity:RefreshRecovery:Keys:{keyId}"] = key
            }).Build();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            var simultaneous = await Task.WhenAll(
                RotateAtAsync(now),
                RotateAtAsync(now));
            var first = Assert.IsType<RotatedStudentSession>(simultaneous[0]);
            var concurrentRetry = Assert.IsType<RotatedStudentSession>(simultaneous[1]);
            Assert.Equal(first.RefreshToken, concurrentRetry.RefreshToken);
            Assert.Equal(first.ExpiresAt, concurrentRetry.ExpiresAt);

            RotatedStudentSession retry;
            await using (var context = new EduPlatformDbContext(options))
            {
                var service = CreateService(context, configuration, now.AddSeconds(30));
                retry = Assert.IsType<RotatedStudentSession>(
                    await service.RotateAsync(originalToken, requestId, CancellationToken.None));
            }

            Assert.Equal(first.RefreshToken, retry.RefreshToken);
            Assert.Equal(first.ExpiresAt, retry.ExpiresAt);
            Assert.Equal(first.SessionId, retry.SessionId);

            await using (var verification = new EduPlatformDbContext(options))
            {
                var history = await verification.ConsumedStudentRefreshTokens.AsNoTracking()
                    .SingleAsync(x => x.TokenHash == originalHash);
                Assert.Equal(requestId, history.RefreshRequestId);
                Assert.NotNull(history.RecoveryCiphertext);
                Assert.NotEmpty(history.RecoveryCiphertext!);
                Assert.Equal(12, history.RecoveryNonce!.Length);
                Assert.Equal(16, history.RecoveryTag!.Length);
                Assert.Equal(keyId, history.RecoveryKeyId);
                Assert.True(history.RecoveryExpiresAt > now);
                Assert.NotEqual(first.RefreshToken, Encoding.UTF8.GetString(history.RecoveryCiphertext!));
            }

            await using (var cleanup = new EduPlatformDbContext(options))
            {
                var scrubbed = await cleanup.ConsumedStudentRefreshTokens
                    .Where(x => x.RecoveryExpiresAt <= now.AddMinutes(3))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.RecoveryCiphertext, (byte[]?)null)
                        .SetProperty(x => x.RecoveryNonce, (byte[]?)null)
                        .SetProperty(x => x.RecoveryTag, (byte[]?)null)
                        .SetProperty(x => x.RecoveryKeyId, (string?)null)
                        .SetProperty(x => x.RecoveryExpiresAt, (DateTimeOffset?)null));
                Assert.Equal(1, scrubbed);
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var history = await verification.ConsumedStudentRefreshTokens.AsNoTracking()
                    .SingleAsync(x => x.TokenHash == originalHash);
                Assert.Equal(requestId, history.RefreshRequestId);
                Assert.Null(history.RecoveryCiphertext);
                Assert.Null(history.RecoveryNonce);
                Assert.Null(history.RecoveryTag);
                Assert.Null(history.RecoveryKeyId);
                Assert.Null(history.RecoveryExpiresAt);
                var persisted = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                Assert.Null(persisted.RevokedAt);
            }

            await using (var expiredRetryContext = new EduPlatformDbContext(options))
            {
                var service = CreateService(expiredRetryContext, configuration, now.AddMinutes(3).AddSeconds(10));
                Assert.Null(await service.RotateAsync(originalToken, requestId, CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                Assert.Null(persisted.RevokedAt);
                Assert.Equal(0, await verification.SecurityAuditEvents.CountAsync(
                    x => x.EventType == "session.refresh_reuse" && x.SessionId == session.Id));
                Assert.Equal(1, await verification.SecurityAuditEvents.CountAsync(
                    x => x.EventType == "session.refresh_recovery_denied" &&
                         x.Outcome == "recovery_expired_or_unavailable" && x.SessionId == session.Id));
            }

            await using (var replayContext = new EduPlatformDbContext(options))
            {
                var service = CreateService(replayContext, configuration, now.AddMinutes(3).AddSeconds(20));
                Assert.Null(await service.RotateAsync(originalToken, Guid.NewGuid(), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
                Assert.NotNull(persisted.RevokedAt);
                Assert.Equal(2, await verification.SecurityAuditEvents.CountAsync(
                    x => x.EventType == "session.refresh_recovered" && x.SessionId == session.Id));
                Assert.Equal(1, await verification.SecurityAuditEvents.CountAsync(
                    x => x.EventType == "session.refresh_reuse" && x.SessionId == session.Id));
            }

            async Task<RotatedStudentSession?> RotateAtAsync(DateTimeOffset callTime)
            {
                await using var context = new EduPlatformDbContext(options);
                var service = CreateService(context, configuration, callTime);
                return await service.RotateAsync(originalToken, requestId, CancellationToken.None);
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


    [Theory]
    [InlineData("revoked-session", "session_unusable")]
    [InlineData("suspended-account", "account_inactive")]
    public async Task RecoveryIsDeniedWhenSessionOrAccountBecomesUnusable(string scenario, string expectedOutcome)
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformRecoveryDenied_{Guid.NewGuid():N}";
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
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
            const string originalToken = "student-refresh-token-denied-recovery";
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(account.Id, Hash(originalToken), now.AddMinutes(-1), now.AddDays(30));
            var requestId = Guid.NewGuid();
            const string keyId = "student-test-v1";
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StudentSecurity:RefreshRecovery:ActiveKeyId"] = keyId,
                [$"StudentSecurity:RefreshRecovery:Keys:{keyId}"] =
                    Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            }).Build();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            await using (var rotateContext = new EduPlatformDbContext(options))
            {
                var service = CreateService(rotateContext, configuration, now);
                Assert.NotNull(await service.RotateAsync(originalToken, requestId, CancellationToken.None));
            }

            await using (var invalidateContext = new EduPlatformDbContext(options))
            {
                var persistedAccount = await invalidateContext.StudentAccounts.SingleAsync(x => x.Id == account.Id);
                var persistedSession = await invalidateContext.StudentSessions.SingleAsync(x => x.Id == session.Id);
                if (scenario == "revoked-session")
                    persistedSession.Revoke(now.AddSeconds(10));
                else
                    persistedAccount.Suspend();
                await invalidateContext.SaveChangesAsync();
            }

            await using (var retryContext = new EduPlatformDbContext(options))
            {
                var service = CreateService(retryContext, configuration, now.AddSeconds(30));
                Assert.Null(await service.RotateAsync(originalToken, requestId, CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                Assert.Equal(1, await verification.SecurityAuditEvents.AsNoTracking().CountAsync(x =>
                    x.EventType == "session.refresh_recovery_denied" &&
                    x.Outcome == expectedOutcome && x.SessionId == session.Id));
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking().CountAsync(x =>
                    x.EventType == "session.refresh_recovered" && x.SessionId == session.Id));
                var persistedSession = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);
                if (scenario == "revoked-session")
                    Assert.NotNull(persistedSession.RevokedAt);
                else
                    Assert.Null(persistedSession.RevokedAt);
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


    private static StudentSessionService CreateService(
        EduPlatformDbContext context, IConfiguration configuration, DateTimeOffset now) =>
        new(new StudentAccountRepository(context), new StudentSessionRepository(context),
            new SecurityAuditRepository(context), new StudentRefreshTokenRecoveryProtector(configuration),
            new FixedTimeProvider(now));

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
