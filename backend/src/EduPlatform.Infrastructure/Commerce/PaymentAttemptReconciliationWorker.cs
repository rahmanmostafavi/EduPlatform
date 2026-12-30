using EduPlatform.Application.Commerce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduPlatform.Infrastructure.Commerce;

/// <summary>Periodically inquiries eligible attempts; uncertain outcomes are retried and never treated as unpaid.</summary>
public sealed class PaymentAttemptReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<PaymentAttemptReconciliationWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, clock);
        do
        {
            try { await ReconcileBatchAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Payment reconciliation batch failed."); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ReconcileBatchAsync(CancellationToken ct)
    {
        await using var scope=scopeFactory.CreateAsyncScope();
        var services=scope.ServiceProvider;
        var repository=services.GetRequiredService<IPaymentAttemptRepository>();
        var resolver=services.GetService<IPaymentGatewayResolver>();
        if(resolver is null) return; // No provider resolver configured yet.
        var confirmations=services.GetRequiredService<ICoursePaymentConfirmationRepository>();
        var due=await repository.GetDueForInquiryAsync(clock.GetUtcNow(),BatchSize,ct);
        foreach(var attempt in due)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var gateway=resolver.Resolve(attempt.ProviderCode);
                if(gateway is not IPaymentGatewayInquiry inquiry)
                {
                    var unsupportedCheckedAt=clock.GetUtcNow();
                    await repository.RecordInquiryAsync(attempt.AttemptId,"Unsupported",unsupportedCheckedAt,
                        unsupportedCheckedAt.Add(RetryDelay(attempt.InquiryCount+1)),"InquiryNotSupported",ct);
                    continue;
                }
                var result=await inquiry.InquiryAsync(new PaymentInquiryRequest(attempt.AttemptId,attempt.PurchaseId,
                    attempt.ProviderCode,attempt.IdempotencyKey,attempt.ProviderPaymentReference),ct);
                result.Validate();
                if(result.Outcome==PaymentInquiryOutcome.Paid)
                {
                    await confirmations.ConfirmVerifiedPaymentAsync(attempt.AttemptId,result.VerifiedPayment!,ct);
                    logger.LogInformation("Reconciled payment attempt {AttemptId} as paid.",attempt.AttemptId);
                    continue;
                }
                var checkedAt=result.CheckedAt;
                var next=checkedAt.Add(RetryDelay(attempt.InquiryCount+1));
                await repository.RecordInquiryAsync(attempt.AttemptId,result.Outcome.ToString(),checkedAt,next,
                    result.ProviderStatusCode,ct);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
            catch(Exception exception)
            {
                var checkedAt=clock.GetUtcNow();
                var next=checkedAt.Add(RetryDelay(attempt.InquiryCount+1));
                var code=exception.GetType().Name;
                if(code.Length>100) code=code[..100];
                try { await repository.RecordInquiryAsync(attempt.AttemptId,"Unknown",checkedAt,next,code,ct); }
                catch(Exception recordException) when(recordException is not OperationCanceledException)
                { logger.LogError(recordException,"Could not persist inquiry retry for attempt {AttemptId}.",attempt.AttemptId); }
                logger.LogWarning(exception,"Inquiry for payment attempt {AttemptId} failed; retry scheduled.",attempt.AttemptId);
            }
        }
    }

    private static TimeSpan RetryDelay(int attemptNumber)
    {
        var exponent=Math.Clamp(attemptNumber-1,0,8);
        var minutes=Math.Min(360,5*Math.Pow(2,exponent));
        return TimeSpan.FromMinutes(minutes);
    }
}
