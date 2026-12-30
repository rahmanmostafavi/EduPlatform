using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>
/// Performs one bounded cleanup batch per interval. Counter cleanup never participates
/// in request processing and never logs partition identifiers or key material.
/// </summary>
public sealed class IdentityRateLimitCounterCleanupWorker(
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<IdentityRateLimitCounterCleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(15);
    private const int BatchSize = 1000;
    private const int CommandTimeoutSeconds = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, timeProvider);
        do
        {
            try
            {
                var connectionString = configuration.GetConnectionString("EduPlatform");
                if (string.IsNullOrWhiteSpace(connectionString))
                    continue;

                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(stoppingToken);

                await using var command = connection.CreateCommand();
                command.CommandText = "[identity].[PurgeExpiredIdentityRateLimitCounters]";
                command.CommandType = CommandType.StoredProcedure;
                command.CommandTimeout = CommandTimeoutSeconds;
                command.Parameters.Add(new SqlParameter("@NowUtc", SqlDbType.DateTime2)
                {
                    Value = timeProvider.GetUtcNow().UtcDateTime
                });
                command.Parameters.Add(new SqlParameter("@BatchSize", SqlDbType.Int)
                {
                    Value = BatchSize
                });

                var deleted = Convert.ToInt32(await command.ExecuteScalarAsync(stoppingToken));
                if (deleted > 0)
                    logger.LogInformation("Deleted {Count} expired identity rate-limit counters.", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "Identity rate-limit counter cleanup failed. Exception type: {ExceptionType}.",
                    exception.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
