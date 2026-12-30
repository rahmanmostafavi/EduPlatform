using EduPlatform.Application.Commerce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Commerce;

/// <summary>
/// Marks checkout attempts expired after their persisted deadline. Late callbacks remain
/// verifiable by the confirmation flow, which deliberately accepts Expired attempts.
/// </summary>
public sealed class PaymentAttemptExpiryWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<PaymentAttemptExpiryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, clock);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IPaymentAttemptRepository>();
                var expiredCount = await repository.ExpireDueAsync(clock.GetUtcNow(), stoppingToken);
                if (expiredCount > 0)
                    logger.LogInformation("Expired {Count} payment attempts.", expiredCount);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Payment attempt expiry sweep failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
