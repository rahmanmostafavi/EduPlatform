using System.Collections.Concurrent;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class SqlOneTimePasswordServiceSqlServerTests
{
    private const string PhoneOne = "+989123456789";
    private const string PhoneTwo = "+989123456780";
    private static readonly byte[] HmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

    [Fact]
    public async Task CodeIsHashedAndCanBeVerifiedByAnotherServiceInstance()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();

        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, CancellationToken.None);
        }

        var code = delivery.GetCode(PhoneOne);
        await using (var verificationContext = database.CreateContext())
        {
            var stored = await verificationContext.OtpChallenges.AsNoTracking().SingleAsync();
            Assert.Equal(OtpChallengeStatus.Active, stored.Status);
            Assert.Equal(32, stored.CodeHash.Length);
            Assert.NotEqual(code, Convert.ToHexString(stored.CodeHash));
            var verifier = new SqlOneTimePasswordService(verificationContext, delivery, TimeProvider.System, HmacKey);
            Assert.True(await verifier.VerifyCodeAsync(PhoneOne, code, CancellationToken.None));
        }
    }

    [Fact]
    public async Task PairVerificationIsAtomicAndIncrementsOnlyTheWrongChallenge()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, "student-phone-change", CancellationToken.None);
            await service.RequestCodeAsync(PhoneTwo, "student-phone-change", CancellationToken.None);
        }

        var firstCode = delivery.GetCode(PhoneOne);
        var secondCode = delivery.GetCode(PhoneTwo);
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.False(await service.VerifyCodesAsync(
                PhoneOne, DifferentCode(firstCode), PhoneTwo, secondCode, "student-phone-change", CancellationToken.None));
        }

        await using (var verification = database.CreateContext())
        {
            var rows = await verification.OtpChallenges.AsNoTracking().OrderBy(x => x.PhoneNumberE164).ToListAsync();
            Assert.All(rows, row => Assert.Equal(OtpChallengeStatus.Active, row.Status));
            Assert.Equal(1, rows.Single(x => x.PhoneNumberE164 == PhoneOne).Attempts);
            Assert.Equal(0, rows.Single(x => x.PhoneNumberE164 == PhoneTwo).Attempts);
        }

        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.True(await service.VerifyCodesAsync(
                PhoneOne, firstCode, PhoneTwo, secondCode, "student-phone-change", CancellationToken.None));
        }
    }

    [Fact]
    public async Task InvalidationRevokesActivePhoneChangeChallengeAndErasesDigest()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, "student-phone-change", CancellationToken.None);
            Assert.True(await service.InvalidateCodeAsync(PhoneOne, "student-phone-change", CancellationToken.None));
        }

        var code = delivery.GetCode(PhoneOne);
        await using (var verification = database.CreateContext())
        {
            var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
            Assert.Equal(OtpChallengeStatus.Failed, challenge.Status);
            Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
            var service = new SqlOneTimePasswordService(verification, delivery, TimeProvider.System, HmacKey);
            Assert.False(await service.VerifyCodeAsync(
                PhoneOne, code, "student-phone-change", CancellationToken.None));
        }
    }

    [Fact]
    public async Task ConcurrentVerificationCanConsumeChallengeOnlyOnce()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, CancellationToken.None);
        }

        var code = delivery.GetCode(PhoneOne);
        var results = await Task.WhenAll(
            VerifyInNewContextAsync(database, delivery, code),
            VerifyInNewContextAsync(database, delivery, code));
        Assert.Single(results.Where(result => result));
        Assert.Single(results.Where(result => !result));
    }

    [Fact]
    public async Task ConcurrentRequestsEnforceCooldownAcrossServiceInstances()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        var outcomes = await Task.WhenAll(
            RequestInNewContextAsync(database, delivery),
            RequestInNewContextAsync(database, delivery));

        Assert.Single(outcomes.Where(result => result));
        Assert.Single(outcomes.Where(result => !result));
        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.OtpChallenges.CountAsync());
    }

    [Fact]
    public async Task FiveFailedAttemptsLockChallengeAndEraseDigest()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, CancellationToken.None);
        }

        var validCode = delivery.GetCode(PhoneOne);
        for (var attempt = 0; attempt < OtpChallenge.MaximumAttempts; attempt++)
        {
            await using var context = database.CreateContext();
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.False(await service.VerifyCodeAsync(PhoneOne, DifferentCode(validCode), CancellationToken.None));
        }

        await using (var verification = database.CreateContext())
        {
            var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
            Assert.Equal(OtpChallengeStatus.Locked, challenge.Status);
            Assert.Equal(OtpChallenge.MaximumAttempts, challenge.Attempts);
            Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
        }

        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.False(await service.VerifyCodeAsync(PhoneOne, validCode, CancellationToken.None));
        }
    }

    [Fact]
    public async Task ConcurrentWrongAttemptsCannotExceedMaximumOrLeaveChallengeActive()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, CancellationToken.None);
        }

        var validCode = delivery.GetCode(PhoneOne);
        var wrongCode = DifferentCode(validCode);
        var outcomes = await Task.WhenAll(
            Enumerable.Range(0, OtpChallenge.MaximumAttempts + 3)
                .Select(_ => VerifyWrongInNewContextAsync(database, delivery, wrongCode)));

        Assert.All(outcomes, result => Assert.False(result));
        await using var verification = database.CreateContext();
        var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync();
        Assert.Equal(OtpChallengeStatus.Locked, challenge.Status);
        Assert.Equal(OtpChallenge.MaximumAttempts, challenge.Attempts);
        Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task CodeCannotBeVerifiedForAnotherPurpose()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var delivery = new CapturingDelivery();
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await service.RequestCodeAsync(PhoneOne, "student.signup", CancellationToken.None);
        }

        var code = delivery.GetCode(PhoneOne);
        await using (var context = database.CreateContext())
        {
            var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.False(await service.VerifyCodeAsync(PhoneOne, code, "teacher.signup", CancellationToken.None));
            Assert.True(await service.VerifyCodeAsync(PhoneOne, code, "student.signup", CancellationToken.None));
        }
    }

    private static string DifferentCode(string firstCode) => firstCode == "999999" ? "000000" : "999999";

    private static async Task<bool> VerifyInNewContextAsync(
        TestDatabase database, CapturingDelivery delivery, string code)
    {
        await using var context = database.CreateContext();
        var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
        return await service.VerifyCodeAsync(PhoneOne, code, CancellationToken.None);
    }

    private static async Task<bool> VerifyWrongInNewContextAsync(
        TestDatabase database, CapturingDelivery delivery, string wrongCode)
    {
        await using var context = database.CreateContext();
        var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
        return await service.VerifyCodeAsync(PhoneOne, wrongCode, CancellationToken.None);
    }

    private static async Task<bool> RequestInNewContextAsync(TestDatabase database, CapturingDelivery delivery)
    {
        await using var context = database.CreateContext();
        var service = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
        try
        {
            await service.RequestCodeAsync(PhoneOne, CancellationToken.None);
            return true;
        }
        catch (OtpRequestThrottledException)
        {
            return false;
        }
    }

    private sealed class CapturingDelivery : IOneTimePasswordDelivery
    {
        private readonly ConcurrentDictionary<string, string> _codes = new(StringComparer.Ordinal);
        public string GetCode(string phone) => _codes[phone];
        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            _codes[phoneNumberE164] = code;
            return Task.CompletedTask;
        }
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly string _databaseName;
        private readonly string _masterConnectionString;
        private readonly string _databaseConnectionString;

        private TestDatabase(string databaseName, string masterConnectionString, string databaseConnectionString)
        {
            _databaseName = databaseName;
            _masterConnectionString = masterConnectionString;
            _databaseConnectionString = databaseConnectionString;
        }

        public static async Task<TestDatabase> CreateAsync(string baseConnectionString)
        {
            var databaseName = $"EduPlatformOtp_{Guid.NewGuid():N}";
            var master = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
            await using (var connection = new SqlConnection(master.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"CREATE DATABASE [{databaseName}]";
                await command.ExecuteNonQueryAsync();
            }

            var database = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
            var result = new TestDatabase(databaseName, master.ConnectionString, database.ConnectionString);
            await using (var context = result.CreateContext())
                await context.Database.MigrateAsync();
            return result;
        }

        public EduPlatformDbContext CreateContext() =>
            new(new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(_databaseConnectionString)
                .Options);

        public async ValueTask DisposeAsync()
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(_masterConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]";
            await command.ExecuteNonQueryAsync();
        }
    }
}
