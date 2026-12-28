using System.Data;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class DistributedIdentityRateLimitSqlServerTests
{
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
            const string digestA = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
            const string digestB = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";

            var seedBucket = $$"""[{"policyId":"z-full","digestHex":"{{digestB}}","windowSeconds":60,"permitLimit":1}]""";
            Assert.True(await ConsumeAsync(context, seedBucket, now));

            var rejectedBatch = $$"""[
                {"policyId":"a-new","digestHex":"{{digestA}}","windowSeconds":60,"permitLimit":1},
                {"policyId":"z-full","digestHex":"{{digestB}}","windowSeconds":60,"permitLimit":1}
            ]""";
            Assert.False(await ConsumeAsync(context, rejectedBatch, now));

            // The first bucket in the rejected batch must have rolled back with the second.
            var retryFirstBucket = $$"""[{"policyId":"a-new","digestHex":"{{digestA}}","windowSeconds":60,"permitLimit":1}]""";
            Assert.True(await ConsumeAsync(context, retryFirstBucket, now));
            Assert.False(await ConsumeAsync(context, retryFirstBucket, now));

            // A separately-created context uses the same SQL-backed counter.
            await using var secondContext = new EduPlatformDbContext(options);
            Assert.False(await ConsumeAsync(secondContext, seedBucket, now));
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

    private static async Task<bool> ConsumeAsync(
        EduPlatformDbContext context,
        string bucketsJson,
        DateTime nowUtc)
    {
        var allowed = new SqlParameter("@Allowed", SqlDbType.Bit)
        {
            Direction = ParameterDirection.Output
        };

        await context.Database.ExecuteSqlRawAsync(
            "EXEC [identity].[ConsumeRateLimitBuckets] @BucketsJson, @NowUtc, @Allowed OUTPUT",
            new object[]
            {
                new SqlParameter("@BucketsJson", SqlDbType.NVarChar, 4000) { Value = bucketsJson },
                new SqlParameter("@NowUtc", SqlDbType.DateTime2) { Value = nowUtc },
                allowed
            });

        return allowed.Value is bool result && result;
    }
}
