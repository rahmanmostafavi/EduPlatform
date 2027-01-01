using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Runs retention batches periodically; logs counts and exception types only.</summary>
public sealed class ExceptionalRecoveryEvidenceRetentionWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ExceptionalRecoveryEvidenceRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var retention = scope.ServiceProvider
                    .GetRequiredService<ExceptionalRecoveryEvidenceRetentionService>();
                var totalDeleted = 0;
                int batchDeleted;
                do
                {
                    batchDeleted = await retention.ProcessBatchAsync(stoppingToken);
                    totalDeleted += batchDeleted;
                }
                while (batchDeleted >= ExceptionalRecoveryEvidenceRetentionService.BatchSize);

                if (totalDeleted > 0)
                    logger.LogInformation("Exceptional recovery evidence retention erased {EvidenceCount} evidence records.", totalDeleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Exceptional recovery evidence retention batch failed. ExceptionType={ExceptionType}",
                    exception.GetType().Name);
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }
}
