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

public sealed class AdminSessionRefreshConcurrencySqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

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

    private sealed class GatedAdminSessionRepository(
        IAdminSessionRepository inner,
        TwoPartyGate gate) : IAdminSessionRepository
    {
        public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(
            Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit,
            CancellationToken cancellationToken) =>
            inner.GetActiveSessionsAsync(adminAccountId, now, inactivityLimit, cancellationToken);

        public Task<bool> AddWithinDeviceLimitAsync(
            AdminSession session, int maximumActiveSessions, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            inner.AddWithinDeviceLimitAsync(
                session, maximumActiveSessions, now, inactivityLimit, cancellationToken);

        public async Task<AdminSession?> GetByRefreshTokenHashAsync(
            string refreshTokenHash, CancellationToken cancellationToken)
        {
            var session = await inner.GetByRefreshTokenHashAsync(refreshTokenHash, cancellationToken);
            await gate.ArriveAsync(cancellationToken);
            return session;
        }

        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
            inner.RevokeAsync(sessionId, revokedAt, cancellationToken);

        public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
            inner.RevokeAllActiveAsync(adminAccountId, revokedAt, cancellationToken);

        public Task<bool> RotateWithHistoryAsync(
            AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken) =>
            inner.RotateWithHistoryAsync(session, consumedToken, cancellationToken);

        public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(
            string tokenHash, CancellationToken cancellationToken) =>
            inner.GetConsumedTokenByHashAsync(tokenHash, cancellationToken);

        public Task RevokeTokenFamilyAsync(
            Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
            inner.RevokeTokenFamilyAsync(tokenFamilyId, revokedAt, cancellationToken);
    }

    [Fact]
    public async Task ConcurrentRefreshOfSameAdministratorTokenHasOneWinnerAndOneDeadlockVictim()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformAdminRefreshRace_{Guid.NewGuid():N}";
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
            var account = AdminAccount.Create(
                $"admin-race-{Guid.NewGuid():N}", "integration-password-hash", now);
            account.SetPendingTotpSecret("encrypted-integration-secret", now);
            account.EnableTotp(now);
            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                await seed.SaveChangesAsync();
            }

            CreatedAdminSession created;
            await using (var createSession = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(createSession);
                var sessionService = new AdminSessionService(
                    accountRepository,
                    new AdminSessionRepository(createSession),
                    new SecurityAuditRepository(createSession),
                    new AdminIdentityTransaction(createSession),
                    new FixedTimeProvider(now));
                created = (await sessionService.CreateAsync(
                    account.Id, "sqlserver-concurrency-test", CancellationToken.None))!;
                Assert.NotNull(created);
            }

            var gate = new TwoPartyGate();
            var attempts = await Task.WhenAll(
                RotateAsync(created.RefreshToken, gate),
                RotateAsync(created.RefreshToken, gate));

            Assert.Single(attempts.Where(x => x.Result is not null));
            Assert.Single(attempts.Where(x => IsDeadlockVictim(x.Error)));

            await using (var verify = new EduPlatformDbContext(options))
            {
                var session = await verify.AdminSessions.SingleAsync(x => x.Id == created.SessionId);
                var originalHash = Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(created.RefreshToken)));
                Assert.NotEqual(originalHash, session.RefreshTokenHash);
                Assert.Null(session.RevokedAt);

                Assert.Single(await verify.ConsumedAdminRefreshTokens
                    .Where(x => x.AdminAccountId == account.Id).ToListAsync());
                Assert.Single(await verify.SecurityAuditEvents
                    .Where(x => x.AccountId == account.Id && x.EventType == "admin.session.refresh")
                    .ToListAsync());
                Assert.False(await verify.SecurityAuditEvents.AnyAsync(
                    x => x.AccountId == account.Id && x.EventType == "admin.session.refresh_reuse"));
            }

            async Task<(RotatedAdminSession? Result, Exception? Error)> RotateAsync(
                string token, TwoPartyGate refreshGate)
            {
                await using var context = new EduPlatformDbContext(options);
                var repository = new GatedAdminSessionRepository(
                    new AdminSessionRepository(context), refreshGate);
                var service = new AdminSessionService(
                    new AdminAccountRepository(context),
                    repository,
                    new SecurityAuditRepository(context),
                    new AdminIdentityTransaction(context),
                    new FixedTimeProvider(now));
                try
                {
                    return (await service.RotateAsync(token, CancellationToken.None), null);
                }
                catch (Exception exception)
                {
                    return (null, exception);
                }
            }

            static bool IsDeadlockVictim(Exception? exception)
            {
                for (var current = exception; current is not null; current = current.InnerException)
                    if (current is SqlException sqlException && sqlException.Number == 1205)
                        return true;
                return false;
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
}
