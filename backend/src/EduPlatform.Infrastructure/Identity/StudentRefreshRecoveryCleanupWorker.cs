using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Scrubs expired encrypted refresh recovery material while retaining consumed-token hashes for replay detection.</summary>
public sealed class StudentRefreshRecoveryCleanupWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<StudentRefreshRecoveryCleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<EduPlatformDbContext>();
                var now = timeProvider.GetUtcNow();
                var scrubbed = await db.ConsumedStudentRefreshTokens
                    .Where(x => x.RecoveryExpiresAt != null && x.RecoveryExpiresAt <= now)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.RefreshRequestId, (Guid?)null)
                        .SetProperty(x => x.RecoveryCiphertext, (byte[]?)null)
                        .SetProperty(x => x.RecoveryNonce, (byte[]?)null)
                        .SetProperty(x => x.RecoveryTag, (byte[]?)null)
                        .SetProperty(x => x.RecoveryKeyId, (string?)null)
                        .SetProperty(x => x.RecoveryExpiresAt, (DateTimeOffset?)null), stoppingToken);
                if (scrubbed > 0)
                    logger.LogInformation("Scrubbed expired student refresh recovery material from {Count} consumed-token records.", scrubbed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Student refresh recovery cleanup failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
