using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class OtpChallengeCleanupWorkerSqlServerTests
{
    [Fact]
    public async Task CleanupDeletesOnlyChallengesPastTwentyFourHourRetentionWindow()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformOtpCleanup_{Guid.NewGuid():N}";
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
            var overdue = CreateChallenge(now.AddHours(-25));
            var boundary = CreateChallenge(now.AddHours(-23).AddMinutes(-59));
            var recent = CreateChallenge(now.AddHours(-23));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.OtpChallenges.AddRange(overdue, boundary, recent);
                await setup.SaveChangesAsync();
            }

            var services = new ServiceCollection();
            services.AddScoped(_ => new EduPlatformDbContext(options));
            await using var provider = services.BuildServiceProvider();
            var worker = new OtpChallengeCleanupWorker(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);

            await worker.CleanupOnceAsync();

            await using var verification = new EduPlatformDbContext(options);
            var remaining = await verification.OtpChallenges.AsNoTracking()
                .OrderBy(challenge => challenge.ExpiresAt)
                .ToListAsync();

            Assert.Equal(2, remaining.Count);
            Assert.DoesNotContain(remaining, challenge => challenge.Id == overdue.Id);
            Assert.Contains(remaining, challenge => challenge.Id == boundary.Id);
            Assert.Contains(remaining, challenge => challenge.Id == recent.Id);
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

    private static OtpChallenge CreateChallenge(DateTimeOffset expiresAt) =>
        OtpChallenge.CreatePendingDelivery(
            $"+989{Random.Shared.NextInt64(100000000, 999999999)}",
            "cleanup-test",
            Enumerable.Repeat((byte)7, 32).ToArray(),
            expiresAt.AddMinutes(-3),
            expiresAt,
            expiresAt.AddMinutes(-2));
}
