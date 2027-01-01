using System.Data;
using EduPlatform.Infrastructure.Persistence;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class DistributedIdentityRateLimitSqlServerTests
{
    [Fact]
    public async Task MissingHmacKeyFailsClosedBeforeOpeningDatabase()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:EduPlatform"] = "Server=127.0.0.1;Database=Unavailable;User Id=invalid;Password=invalid;TrustServerCertificate=True;Connect Timeout=1"
            })
            .Build();
        var store = new IdentityRateLimitStore(configuration);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryConsumeAsync(
                [new IdentityRateLimitBucket("student.otp", "account:test", 60, 5)],
                CancellationToken.None));

        Assert.Contains("HmacKey", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviousHmacKeyMustDifferFromCurrentKey()
    {
        var key = Convert.ToBase64String(
            Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:EduPlatform"] = "Server=127.0.0.1;Database=Unavailable;User Id=invalid;Password=invalid;TrustServerCertificate=True;Connect Timeout=1",
                ["IdentityRateLimiting:HmacKey"] = key,
                ["IdentityRateLimiting:PreviousHmacKey"] = key
            })
            .Build();
        var store = new IdentityRateLimitStore(configuration);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryConsumeAsync(
                [new IdentityRateLimitBucket("student.otp", "account:test", 60, 5)],
                CancellationToken.None));

        Assert.Contains("PreviousHmacKey", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedPolicyIdentifierIsRejectedBeforeDatabaseAccess()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:EduPlatform"] = "Server=127.0.0.1;Database=Unavailable;User Id=invalid;Password=invalid;TrustServerCertificate=True;Connect Timeout=1",
                ["IdentityRateLimiting:HmacKey"] = Convert.ToBase64String(
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray())
            })
            .Build();
        var store = new IdentityRateLimitStore(configuration);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.TryConsumeAsync(
                [new IdentityRateLimitBucket("untrusted policy", "account:test", 60, 5)],
                CancellationToken.None));
    }

    [Fact]
    public async Task AtomicBucketConsumptionSharesCountersAndRollsBackAllBucketsOnRejection()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return; // The dedicated SQL Server CI job supplies this connection string.

        var databaseName = $"EduPlatformRateLimit_{Guid.NewGuid():N}";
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
            await using var context = new EduPlatformDbContext(options);
            await context.Database.MigrateAsync();

            var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

            // The complete OTP issuance policy is eight buckets and must be
            // consumed atomically by the same SQL stored procedure.
            var otpIssuanceBatch = new[]
            {
                new IdentityRateLimitBucket("identity.network.v1", "ip:otp", 60, 60),
                new IdentityRateLimitBucket("identity.identifier.v1", "phone:otp", 300, 5),
                new IdentityRateLimitBucket("identity.action.student.register", "all", 60, 10),
                new IdentityRateLimitBucket("identity.global.v1", "all", 60, 300),
                new IdentityRateLimitBucket("otp.phone.hour.v1", "phone:otp", 3600, 5),
                new IdentityRateLimitBucket("otp.phone.day.v1", "phone:otp", 86400, 10),
                new IdentityRateLimitBucket("otp.account.day.v1", "account:otp", 86400, 10),
                new IdentityRateLimitBucket("otp.global.day.v1", "all", 86400, 500)
            };
            for (var request = 0; request < 5; request++)
                Assert.True(await ConsumeAsync(context, otpIssuanceBatch));
            Assert.False(await ConsumeAsync(context, otpIssuanceBatch));

            var seedBucket = new IdentityRateLimitBucket("z-full", "network:seed", 60, 1);
            Assert.True(await ConsumeAsync(context, seedBucket));

            var rejectedBatch = new[]
            {
                new IdentityRateLimitBucket("a-new", "network:new", 60, 1),
                seedBucket
            };
            Assert.False(await ConsumeAsync(context, rejectedBatch));

            // The first bucket in the rejected batch must have rolled back with the second.
            var retryFirstBucket = new IdentityRateLimitBucket("a-new", "network:new", 60, 1);
            Assert.True(await ConsumeAsync(context, retryFirstBucket));
            Assert.False(await ConsumeAsync(context, retryFirstBucket));

            // A separately-created context uses the same SQL-backed counter.
            await using var secondContext = new EduPlatformDbContext(options);
            Assert.False(await ConsumeAsync(secondContext, seedBucket));

            // Independent contexts/connections racing for a five-permit bucket must
            // never observe more than five successful consumes across the database.
            var concurrentBucket = new IdentityRateLimitBucket("concurrent", "account:racing", 60, 5);
            var attempts = Enumerable.Range(0, 32).Select(async _ =>
            {
                await using var independentContext = new EduPlatformDbContext(options);
                return await ConsumeAsync(independentContext, concurrentBucket);
            });
            var outcomes = await Task.WhenAll(attempts);
            Assert.Equal(5, outcomes.Count(allowed => allowed));
            Assert.Equal(27, outcomes.Count(allowed => !allowed));

            // A dual-key overlap keeps the new digest counter in sync before the old key is retired.
            var previousKey = Convert.ToBase64String(
                Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
            var currentKey = Convert.ToBase64String(
                Enumerable.Range(33, 32).Select(value => (byte)value).ToArray());
            var rotationBuckets = Enumerable.Range(0, 8)
                .Select(index => new IdentityRateLimitBucket(
                    $"rotation.{index}", "account:rotation", 120, 2))
                .ToArray();

            var previousOnlyStore = CreateStore(databaseBuilder.ConnectionString, previousKey);
            Assert.True(await previousOnlyStore.TryConsumeAsync(rotationBuckets, CancellationToken.None));

            // Keep the original counter window active: waiting past its two-second
            // window would make this test pass even if key rotation reset counters.

            var overlapStore = CreateStore(databaseBuilder.ConnectionString, currentKey, previousKey);
            // The previous-key counter already contains one request. The overlap
            // request must consume both namespaces atomically and exhaust the old one.
            Assert.True(await overlapStore.TryConsumeAsync(rotationBuckets, CancellationToken.None));
            Assert.False(await overlapStore.TryConsumeAsync(rotationBuckets, CancellationToken.None));

            // After retiring the previous key, the current-key counter must retain
            // the overlap request rather than starting a fresh permit window.
            var currentOnlyStore = CreateStore(databaseBuilder.ConnectionString, currentKey);
            Assert.True(await currentOnlyStore.TryConsumeAsync(rotationBuckets, CancellationToken.None));
            Assert.False(await currentOnlyStore.TryConsumeAsync(rotationBuckets, CancellationToken.None));

            await using var cleanupConnection = new SqlConnection(databaseBuilder.ConnectionString);
            await cleanupConnection.OpenAsync();
            await using (var expireCounters = cleanupConnection.CreateCommand())
            {
                expireCounters.CommandText = """
                    UPDATE [identity].[IdentityRateLimitCounters]
                    SET [ExpiresAtUtc] = DATEADD(SECOND, -1, SYSUTCDATETIME())
                    WHERE [PolicyId] = @PolicyId;
                    """;
                expireCounters.Parameters.Add(new SqlParameter("@PolicyId", SqlDbType.VarChar, 80)
                {
                    Value = "rotation.0"
                });
                await expireCounters.ExecuteNonQueryAsync();
            }

            await using (var cleanup = cleanupConnection.CreateCommand())
            {
                cleanup.CommandText = "[identity].[PurgeExpiredIdentityRateLimitCounters]";
                cleanup.CommandType = CommandType.StoredProcedure;
                cleanup.Parameters.Add(new SqlParameter("@NowUtc", SqlDbType.DateTime2)
                {
                    Value = DateTime.UtcNow
                });
                cleanup.Parameters.Add(new SqlParameter("@BatchSize", SqlDbType.Int)
                {
                    Value = 100
                });
                Assert.True(Convert.ToInt32(await cleanup.ExecuteScalarAsync()) >= 2);
            }

            await using (var countRemaining = cleanupConnection.CreateCommand())
            {
                countRemaining.CommandText = """
                    SELECT COUNT(*)
                    FROM [identity].[IdentityRateLimitCounters]
                    WHERE [PolicyId] = @PolicyId;
                    """;
                countRemaining.Parameters.Add(new SqlParameter("@PolicyId", SqlDbType.VarChar, 80)
                {
                    Value = "rotation"
                });
                Assert.Equal(0, Convert.ToInt32(await countRemaining.ExecuteScalarAsync()));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static IdentityRateLimitStore CreateStore(
        string connectionString,
        string currentKey,
        string? previousKey = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:EduPlatform"] = connectionString,
            ["IdentityRateLimiting:HmacKey"] = currentKey
        };
        if (previousKey is not null)
            settings["IdentityRateLimiting:PreviousHmacKey"] = previousKey;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
        return new IdentityRateLimitStore(configuration);
    }

    private static async Task<bool> ConsumeAsync(
        EduPlatformDbContext context,
        params IdentityRateLimitBucket[] buckets)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:EduPlatform"] = context.Database.GetConnectionString(),
                ["IdentityRateLimiting:HmacKey"] = Convert.ToBase64String(
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray())
            })
            .Build();

        var store = new IdentityRateLimitStore(configuration);
        return await store.TryConsumeAsync(buckets, CancellationToken.None);
    }
}
