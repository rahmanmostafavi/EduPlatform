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
    private static readonly TimeSpan MaximumRetryAge = TimeSpan.FromDays(7);
    private static readonly TimeSpan InquiryLeaseDuration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ProviderInquiryTimeout = TimeSpan.FromMinutes(2);
    private const int BatchSize = 4;
    private const int MaximumProviderInquiries = 12;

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
        var claimTime=clock.GetUtcNow();
        var leaseId=Guid.NewGuid();
        var due=await repository.ClaimDueForInquiryAsync(claimTime,leaseId,claimTime.Add(InquiryLeaseDuration),BatchSize,ct);
        foreach(var attempt in due)
        {
            ct.ThrowIfCancellationRequested();
            var eligibilityCheckedAt=clock.GetUtcNow();
            if(attempt.InquiryCount>=MaximumProviderInquiries ||
                eligibilityCheckedAt-attempt.CreatedAt>=MaximumRetryAge)
            {
                await repository.RecordInquiryAsync(attempt.AttemptId,leaseId,"ManualReviewRequired",
                    eligibilityCheckedAt,null,
                    attempt.InquiryCount>=MaximumProviderInquiries
                        ? "MaximumInquiryCountReached"
                        : "MaximumInquiryAgeReached",ct);
                logger.LogWarning("Payment attempt {AttemptId} reached automatic reconciliation limits and requires manual review.",
                    attempt.AttemptId);
                continue;
            }
            try
            {
                var gateway=resolver.Resolve(attempt.ProviderCode);
                if(gateway is not IPaymentGatewayInquiry inquiry)
                {
                    // A missing capability is configuration, not a transient provider result.
                    // Do not burn the provider-inquiry retry budget or loop indefinitely.
                    var checkedAt=clock.GetUtcNow();
                    await repository.RecordInquiryAsync(attempt.AttemptId,leaseId,"ManualReviewRequired",
                        checkedAt,null,"InquiryNotSupported",ct);
                    logger.LogWarning("Payment provider {ProviderCode} does not support inquiry; attempt {AttemptId} requires manual review.",
                        attempt.ProviderCode,attempt.AttemptId);
                    continue;
                }
                using var inquiryTimeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                inquiryTimeout.CancelAfter(ProviderInquiryTimeout);
                var result=await inquiry.InquiryAsync(new PaymentInquiryRequest(attempt.AttemptId,attempt.PurchaseId,
                    attempt.ProviderCode,attempt.IdempotencyKey,attempt.ProviderPaymentReference),inquiryTimeout.Token);
                result.Validate();
                if(result.Outcome==PaymentInquiryOutcome.Paid)
                {
                    await confirmations.ConfirmVerifiedPaymentAsync(attempt.AttemptId,result.VerifiedPayment!,ct);
                    logger.LogInformation("Reconciled payment attempt {AttemptId} as paid.",attempt.AttemptId);
                    continue;
                }
                await RecordRetryOrReviewAsync(repository,attempt,leaseId,result.CheckedAt,result.Outcome.ToString(),
                    result.ProviderStatusCode,ct);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
            catch(Exception exception)
            {
                var checkedAt=clock.GetUtcNow();
                var code=exception.GetType().Name;
                if(code.Length>100) code=code[..100];
                try { await RecordRetryOrReviewAsync(repository,attempt,leaseId,checkedAt,"Unknown",code,ct); }
                catch(Exception recordException) when(recordException is not OperationCanceledException)
                { logger.LogError(recordException,"Could not persist inquiry retry for attempt {AttemptId}.",attempt.AttemptId); }
                logger.LogWarning(exception,"Inquiry for payment attempt {AttemptId} failed; retry scheduled or sent to manual review.",attempt.AttemptId);
            }
        }
    }

    private async Task RecordRetryOrReviewAsync(
        IPaymentAttemptRepository repository,
        PaymentAttemptInquiryContext attempt,
        Guid leaseId,
        DateTimeOffset checkedAt,
        string outcome,
        string? errorCode,
        CancellationToken ct)
    {
        if(attempt.InquiryCount>=MaximumProviderInquiries || checkedAt-attempt.CreatedAt>=MaximumRetryAge)
        {
            await repository.RecordInquiryAsync(attempt.AttemptId,leaseId,"ManualReviewRequired",checkedAt,null,
                attempt.InquiryCount>=MaximumProviderInquiries ? "MaximumInquiryCountReached" : "MaximumInquiryAgeReached",ct);
            logger.LogWarning("Payment attempt {AttemptId} reached automatic reconciliation limits and requires manual review.",
                attempt.AttemptId);
            return;
        }

        var next=checkedAt.Add(RetryDelayWithJitter(attempt.InquiryCount+1));
        await repository.RecordInquiryAsync(attempt.AttemptId,leaseId,outcome,checkedAt,next,errorCode,ct);
    }

    private static TimeSpan RetryDelayWithJitter(int attemptNumber)
    {
        var exponent=Math.Clamp(attemptNumber-1,0,8);
        var baseMinutes=Math.Min(360,5*Math.Pow(2,exponent));
        var jitterFactor=0.8+Random.Shared.NextDouble()*0.4;
        return TimeSpan.FromMinutes(Math.Min(360,baseMinutes*jitterFactor));
    }
}
