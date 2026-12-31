using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentPhoneChangeSqlServerTests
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
    public async Task PhoneChangeAndSessionRevocationRollBackWhenAuditCannotBePersisted()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChange_{Guid.NewGuid():N}";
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
            const string currentPhone = "+989123456789";
            const string newPhone = "+989123456780";
            var account = StudentAccount.Create(currentPhone, now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(
                account.Id, new string('b', 64), now.AddMinutes(-1), now.AddDays(30));
            var delivery = new CapturingOtpDelivery();
            var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(currentPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);
                await otp.RequestCodeAsync(newPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;

            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var repository = new StudentAccountRepository(context);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.ChangePhoneNumberAndRevokeSessionsAsync(
                        account.Id, currentPhone, newPhone, now,
                        token => new SqlOneTimePasswordService(
                            context, delivery, TimeProvider.System, hmacKey).VerifyCodesAsync(
                                currentPhone, delivery.Codes[currentPhone],
                                newPhone, delivery.Codes[newPhone],
                                ChangeStudentPhoneNumberServicePurpose, token),
                        CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                var persistedAccount = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var persistedSession = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);

                Assert.Equal(currentPhone, persistedAccount.PhoneNumberE164);
                Assert.Null(persistedSession.RevokedAt);
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "student.phone.changed"));
                var otpChallenges = await verification.OtpChallenges.AsNoTracking().ToListAsync();
                Assert.Equal(2, otpChallenges.Count);
                Assert.All(otpChallenges, challenge => Assert.Equal(OtpChallengeStatus.Active, challenge.Status));
                Assert.All(otpChallenges, challenge => Assert.Equal(0, challenge.Attempts));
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
    public async Task InvalidPhoneChangeCodePersistsFailedAttemptWithoutChangingAccount()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChangeOtp_{Guid.NewGuid():N}";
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
            const string currentPhone = "+989123456789";
            const string newPhone = "+989123456780";
            var account = StudentAccount.Create(currentPhone, now.AddDays(-1));
            account.VerifyPhone();
            var delivery = new CapturingOtpDelivery();
            var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();

                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(currentPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);
                await otp.RequestCodeAsync(newPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentAccountRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                var changed = await repository.ChangePhoneNumberAndRevokeSessionsAsync(
                    account.Id, currentPhone, newPhone, now,
                    token => otp.VerifyCodesAsync(
                        currentPhone, DifferentCode(delivery.Codes[currentPhone]),
                        newPhone, delivery.Codes[newPhone],
                        ChangeStudentPhoneNumberServicePurpose, token),
                    CancellationToken.None);
                Assert.False(changed);
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verification.StudentAccounts.AsNoTracking().SingleAsync(x => x.Id == account.Id);
                var challenges = await verification.OtpChallenges.AsNoTracking().OrderBy(x => x.PhoneNumberE164).ToListAsync();
                Assert.Equal(currentPhone, persistedAccount.PhoneNumberE164);
                Assert.Equal(1, challenges.Single(x => x.PhoneNumberE164 == currentPhone).Attempts);
                Assert.Equal(0, challenges.Single(x => x.PhoneNumberE164 == newPhone).Attempts);
                Assert.All(challenges, challenge => Assert.Equal(OtpChallengeStatus.Active, challenge.Status));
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

    [Fact]
    public async Task ConcurrentAccountPhoneChangeInvalidatesStaleConfirmationBeforeOtpConsumption()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChangeRace_{Guid.NewGuid():N}";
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
            var now = new DateTimeOffset(2026, 12, 30, 11, 0, 0, TimeSpan.Zero);
            const string originalPhone = "+989123456789";
            const string concurrentPhone = "+989123456781";
            const string requestedNewPhone = "+989123456780";
            var account = StudentAccount.Create(originalPhone, now.AddDays(-1));
            account.VerifyPhone();
            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
            }

            await using (var staleContext = new EduPlatformDbContext(options))
            {
                var repository = new StudentAccountRepository(staleContext);
                _ = await repository.GetByIdAsync(account.Id, CancellationToken.None);

                await using (var concurrentContext = new EduPlatformDbContext(options))
                {
                    var concurrentlyChanged = await concurrentContext.StudentAccounts.SingleAsync(x => x.Id == account.Id);
                    concurrentlyChanged.ChangePhoneNumber(concurrentPhone);
                    await concurrentContext.SaveChangesAsync();
                }

                var otpCallbackInvoked = false;
                var changed = await repository.ChangePhoneNumberAndRevokeSessionsAsync(
                    account.Id, originalPhone, requestedNewPhone, now,
                    _ =>
                    {
                        otpCallbackInvoked = true;
                        return Task.FromResult(true);
                    },
                    CancellationToken.None);
                Assert.False(changed);
                Assert.False(otpCallbackInvoked);
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentAccounts.AsNoTracking().SingleAsync(x => x.Id == account.Id);
                Assert.Equal(concurrentPhone, persisted.PhoneNumberE164);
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

    [Fact]
    public async Task PhoneVerificationAtomicallyConsumesOtpActivatesAccountAndAudits()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneVerificationSuccess_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            var delivery = new CapturingOtpDelivery();
            var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentAccountRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                Assert.True(await repository.VerifyPendingAccountAndConsumeOtpAsync(
                    account.PhoneNumberE164,
                    now,
                    token => otp.VerifyCodeAsync(account.PhoneNumberE164,
                        delivery.Codes[account.PhoneNumberE164], token),
                    CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
                var audit = await verification.SecurityAuditEvents.AsNoTracking()
                    .SingleAsync(x => x.EventType == "student.phone.verified" && x.AccountId == account.Id);
                Assert.Equal(StudentAccountStatus.Active, persisted.Status);
                Assert.Equal(OtpChallengeStatus.Consumed, challenge.Status);
                Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
                Assert.Equal("success", audit.Outcome);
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

    [Fact]
    public async Task InvalidPhoneVerificationCodeCommitsAttemptWithoutActivatingAccount()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneVerificationInvalid_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            var delivery = new CapturingOtpDelivery();
            var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentAccountRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                Assert.False(await repository.VerifyPendingAccountAndConsumeOtpAsync(
                    account.PhoneNumberE164,
                    now,
                    token => otp.VerifyCodeAsync(account.PhoneNumberE164,
                        DifferentCode(delivery.Codes[account.PhoneNumberE164]), token),
                    CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persisted = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
                Assert.Equal(StudentAccountStatus.PendingVerification, persisted.Status);
                Assert.Equal(OtpChallengeStatus.Active, challenge.Status);
                Assert.Equal(1, challenge.Attempts);
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "student.phone.verified"));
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

    [Fact]
    public async Task PhoneVerificationRollsBackOtpConsumptionAndActivationWhenAuditPersistenceFails()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneVerification_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            var delivery = new CapturingOtpDelivery();
            var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;
            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var repository = new StudentAccountRepository(context);
                var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.VerifyPendingAccountAndConsumeOtpAsync(
                        account.PhoneNumberE164,
                        now,
                        token => otp.VerifyCodeAsync(account.PhoneNumberE164,
                            delivery.Codes[account.PhoneNumberE164], token),
                        CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                var persisted = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
                Assert.Equal(StudentAccountStatus.PendingVerification, persisted.Status);
                Assert.Equal(OtpChallengeStatus.Active, challenge.Status);
                Assert.Equal(0, challenge.Attempts);
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "student.phone.verified"));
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

    private const string ChangeStudentPhoneNumberServicePurpose = "student-phone-change";

    private sealed class CapturingOtpDelivery : IOneTimePasswordDelivery
    {
        public Dictionary<string, string> Codes { get; } = new(StringComparer.Ordinal);
        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            Codes[phoneNumberE164] = code;
            return Task.CompletedTask;
        }
    }

    private static string DifferentCode(string code) => code == "999999" ? "000000" : "999999";

    [Fact]
    public async Task SuccessfulPhoneChangeAtomicallyUpdatesAccountRevokesEverySessionAndAudits()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChangeSuccess_{Guid.NewGuid():N}";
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
            var now = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
            const string currentPhone = "+989123456789";
            const string newPhone = "+989123456780";
            var account = StudentAccount.Create(currentPhone, now.AddDays(-1));
            account.VerifyPhone();
            var firstSession = StudentSession.Create(
                account.Id, new string('a', 64), now.AddMinutes(-2), now.AddDays(30), "Android");
            var secondSession = StudentSession.Create(
                account.Id, new string('b', 64), now.AddMinutes(-1), now.AddDays(30), "Tablet");

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.AddRange(firstSession, secondSession);
                await setup.SaveChangesAsync();
                var delivery = new CapturingOtpDelivery();
                var hmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
                var otp = new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, hmacKey);
                await otp.RequestCodeAsync(currentPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);
                await otp.RequestCodeAsync(newPhone, ChangeStudentPhoneNumberServicePurpose, CancellationToken.None);

                await using (var context = new EduPlatformDbContext(options))
                {
                    var repository = new StudentAccountRepository(context);
                    var verifier = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, hmacKey);
                    Assert.True(await repository.ChangePhoneNumberAndRevokeSessionsAsync(
                        account.Id, currentPhone, newPhone, now,
                        token => verifier.VerifyCodesAsync(
                            currentPhone, delivery.Codes[currentPhone],
                            newPhone, delivery.Codes[newPhone],
                            ChangeStudentPhoneNumberServicePurpose, token),
                        CancellationToken.None));
                }
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var persistedSessions = await verification.StudentSessions.AsNoTracking()
                    .Where(x => x.StudentAccountId == account.Id)
                    .OrderBy(x => x.DeviceLabel)
                    .ToListAsync();
                var audit = await verification.SecurityAuditEvents.AsNoTracking()
                    .SingleAsync(x => x.EventType == "student.phone.changed" && x.AccountId == account.Id);

                Assert.Equal(newPhone, persistedAccount.PhoneNumberE164);
                Assert.Equal(2, persistedSessions.Count);
                Assert.All(persistedSessions, session => Assert.Equal(now, session.RevokedAt));
                Assert.Equal("success", audit.Outcome);
                Assert.Equal("student", audit.Source);
                var otpChallenges = await verification.OtpChallenges.AsNoTracking().ToListAsync();
                Assert.Equal(2, otpChallenges.Count);
                Assert.All(otpChallenges, challenge => Assert.Equal(OtpChallengeStatus.Consumed, challenge.Status));
                Assert.All(otpChallenges, challenge => Assert.All(challenge.CodeHash, value => Assert.Equal(0, value)));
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
