using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Removes expired OTP challenge material after a short operational retention window.</summary>
public sealed class OtpChallengeCleanupWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan RetentionAfterExpiry = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>Runs one cleanup pass; exposed for deterministic integration testing.</summary>
    public async Task CleanupOnceAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EduPlatformDbContext>();
        var cutoff = timeProvider.GetUtcNow().Subtract(RetentionAfterExpiry);
        await dbContext.OtpChallenges
            .Where(challenge => challenge.ExpiresAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
