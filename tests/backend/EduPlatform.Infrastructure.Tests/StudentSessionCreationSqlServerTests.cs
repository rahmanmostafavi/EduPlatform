using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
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


    [Fact]
    public async Task OtpAndSessionCreationCommitOrRollbackAsOneTransaction()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformOtpSessionAtomic_{Guid.NewGuid():N}";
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
        var delivery = new CapturingOtpDelivery();
        var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

        try
        {
            var now = DateTimeOffset.UtcNow;
            const string limitedPhone = "+989123456781";
            const string successPhone = "+989123456782";
            const string rollbackPhone = "+989123456783";
            const string invalidPhone = "+989123456784";
            var limitedAccount = StudentAccount.Create(limitedPhone, now.AddDays(-1));
            var successAccount = StudentAccount.Create(successPhone, now.AddDays(-1));
            var rollbackAccount = StudentAccount.Create(rollbackPhone, now.AddDays(-1));
            var invalidAccount = StudentAccount.Create(invalidPhone, now.AddDays(-1));
            limitedAccount.VerifyPhone();
            successAccount.VerifyPhone();
            rollbackAccount.VerifyPhone();
            invalidAccount.VerifyPhone();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.AddRange(limitedAccount, successAccount, rollbackAccount, invalidAccount);
                setup.StudentSessions.AddRange(
                    StudentSession.Create(limitedAccount.Id, new string('a', 64), now.AddHours(-2), now.AddDays(30)),
                    StudentSession.Create(limitedAccount.Id, new string('b', 64), now.AddHours(-1), now.AddDays(30)));
                await setup.SaveChangesAsync();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(limitedPhone, CancellationToken.None);
                await otp.RequestCodeAsync(successPhone, CancellationToken.None);
                await otp.RequestCodeAsync(rollbackPhone, CancellationToken.None);
                await otp.RequestCodeAsync(invalidPhone, CancellationToken.None);
            }

            var callbackInvoked = false;
            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentSessionRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                var blockedSession = StudentSession.Create(limitedAccount.Id, new string('c', 64), now, now.AddDays(30));
                var blockedAudit = SecurityAuditEvent.Create(now, "session.created", limitedAccount.Id,
                    blockedSession.Id, "success", "student");

                Assert.False(await repository.VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
                    blockedSession, blockedAudit, limitedPhone, 2, now, TimeSpan.FromDays(30),
                    token =>
                    {
                        callbackInvoked = true;
                        return otp.VerifyCodeAsync(limitedPhone, delivery.Codes[limitedPhone], token);
                    }, CancellationToken.None));
                Assert.False(callbackInvoked);
            }

            Guid successfulSessionId;
            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentSessionRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                var session = StudentSession.Create(successAccount.Id, new string('d', 64), now, now.AddDays(30));
                successfulSessionId = session.Id;
                var audit = SecurityAuditEvent.Create(now, "session.created", successAccount.Id,
                    session.Id, "success", "student");

                Assert.True(await repository.VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
                    session, audit, successPhone, 2, now, TimeSpan.FromDays(30),
                    token => otp.VerifyCodeAsync(successPhone, delivery.Codes[successPhone], token),
                    CancellationToken.None));
            }

            
            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentSessionRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                var invalidSession = StudentSession.Create(invalidAccount.Id, new string('f', 64), now, now.AddDays(30));
                var invalidAudit = SecurityAuditEvent.Create(now, "session.created", invalidAccount.Id,
                    invalidSession.Id, "success", "student");
                Assert.False(await repository.VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
                    invalidSession, invalidAudit, invalidPhone, 2, now, TimeSpan.FromDays(30),
                    token => otp.VerifyCodeAsync(invalidPhone, DifferentCode(delivery.Codes[invalidPhone]), token),
                    CancellationToken.None));
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;
            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var repository = new StudentSessionRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                var session = StudentSession.Create(rollbackAccount.Id, new string('e', 64), now, now.AddDays(30));
                var audit = SecurityAuditEvent.Create(now, "session.created", rollbackAccount.Id,
                    session.Id, "success", "student");

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
                        session, audit, rollbackPhone, 2, now, TimeSpan.FromDays(30),
                        token => otp.VerifyCodeAsync(rollbackPhone, delivery.Codes[rollbackPhone], token),
                        CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var challenges = await verification.OtpChallenges.AsNoTracking().ToListAsync();
                Assert.Equal(OtpChallengeStatus.Active,
                    challenges.Single(x => x.PhoneNumberE164 == limitedPhone).Status);
                Assert.Equal(OtpChallengeStatus.Consumed,
                    challenges.Single(x => x.PhoneNumberE164 == successPhone).Status);
                Assert.Equal(OtpChallengeStatus.Active,
                    challenges.Single(x => x.PhoneNumberE164 == rollbackPhone).Status);
                var invalidChallenge = challenges.Single(x => x.PhoneNumberE164 == invalidPhone);
                Assert.Equal(OtpChallengeStatus.Active, invalidChallenge.Status);
                Assert.Equal(1, invalidChallenge.Attempts);

                Assert.Equal(2, await verification.StudentSessions.AsNoTracking()
                    .CountAsync(x => x.StudentAccountId == limitedAccount.Id));
                Assert.True(await verification.StudentSessions.AsNoTracking()
                    .AnyAsync(x => x.Id == successfulSessionId));
                Assert.False(await verification.StudentSessions.AsNoTracking()
                    .AnyAsync(x => x.StudentAccountId == rollbackAccount.Id));
                Assert.False(await verification.StudentSessions.AsNoTracking()
                    .AnyAsync(x => x.StudentAccountId == invalidAccount.Id));
                Assert.Equal(1, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created" && x.AccountId == successAccount.Id));
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created" && x.AccountId == rollbackAccount.Id));
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created" && x.AccountId == invalidAccount.Id));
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

    private static string DifferentCode(string code) => code == "999999" ? "000000" : "999999";

    private sealed class CapturingOtpDelivery : IOneTimePasswordDelivery
    {
        public Dictionary<string, string> Codes { get; } = new(StringComparer.Ordinal);

        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            Codes[phoneNumberE164] = code;
            return Task.CompletedTask;
        }
    }

}
