using EduPlatform.Application.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Deletes expired encrypted administrator MFA recovery payloads.</summary>
public sealed class AdminMfaRecoveryResultCleanupWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AdminMfaRecoveryResultCleanupWorker> logger) : BackgroundService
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
                var repository = scope.ServiceProvider.GetRequiredService<IAdminMfaRecoveryResultRepository>();
                var deleted = await repository.DeleteExpiredAsync(timeProvider.GetUtcNow(), stoppingToken);
                if (deleted > 0)
                    logger.LogInformation("Deleted {Count} expired administrator MFA recovery results.", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Administrator MFA recovery result cleanup failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
