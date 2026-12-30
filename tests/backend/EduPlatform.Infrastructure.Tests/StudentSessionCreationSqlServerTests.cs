using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentSessionCreationSqlServerTests
{
    private sealed class RejectAuditSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<SecurityAuditEvent>()
                .Any(entry => entry.State == EntityState.Added) == true)
            {
                throw new InvalidOperationException("Simulated security-audit persistence failure.");
            }

            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task SessionCreationRollsBackWhenSecurityAuditCannotBePersisted()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformSessionCreate_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var plainOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;

            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var session = StudentSession.Create(account.Id, new string('A', 64), now, now.AddDays(30));
                var audit = SecurityAuditEvent.Create(now, "session.created", account.Id, session.Id, "success", "student");
                var repository = new StudentSessionRepository(context);

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.AddWithinDeviceLimitAndAuditAsync(
                        session, audit, 2, now, TimeSpan.FromDays(30), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                Assert.Equal(0, await verification.StudentSessions.AsNoTracking().CountAsync());
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created"));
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
    [Fact]
    public async Task SessionCreationEnforcesTwoActiveDevicesAndIgnoresExpiredOrInactiveSessions()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformDeviceLimit_{Guid.NewGuid():N}";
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
            var now = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var expired = StudentSession.Create(
                account.Id, new string('c', 64), now.AddDays(-40), now.AddDays(-10), "Expired");
            var inactive = StudentSession.Create(
                account.Id, new string('d', 64), now.AddDays(-31), now.AddDays(10), "Inactive");

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.AddRange(expired, inactive);
                await setup.SaveChangesAsync();
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentSessionRepository(context);
                for (var index = 0; index < 2; index++)
                {
                    var session = StudentSession.Create(
                        account.Id, new string((char)('e' + index), 64), now, now.AddDays(30), $"Device-{index + 1}");
                    var audit = SecurityAuditEvent.Create(now, "session.created", account.Id, session.Id, "success", "student");
                    Assert.True(await repository.AddWithinDeviceLimitAndAuditAsync(
                        session, audit, 2, now, TimeSpan.FromDays(30), CancellationToken.None));
                }

                var thirdSession = StudentSession.Create(
                    account.Id, new string('g', 64), now, now.AddDays(30), "Device-3");
                var thirdAudit = SecurityAuditEvent.Create(
                    now, "session.created", account.Id, thirdSession.Id, "success", "student");
                Assert.False(await repository.AddWithinDeviceLimitAndAuditAsync(
                    thirdSession, thirdAudit, 2, now, TimeSpan.FromDays(30), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var sessions = await verification.StudentSessions.AsNoTracking()
                    .Where(x => x.StudentAccountId == account.Id)
                    .ToListAsync();
                Assert.Equal(4, sessions.Count);
                Assert.Equal(2, sessions.Count(x =>
                    x.RevokedAt == null &&
                    x.RefreshTokenExpiresAt > now &&
                    x.LastActivityAt > now.AddDays(-30)));
                Assert.Equal(2, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created" && x.AccountId == account.Id));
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
