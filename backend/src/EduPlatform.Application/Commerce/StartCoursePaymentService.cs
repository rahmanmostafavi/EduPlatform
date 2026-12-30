using EduPlatform.Domain.Commerce;
namespace EduPlatform.Application.Commerce;

/// <summary>Creates a provider checkout from persisted purchase values; client pricing is never accepted.</summary>
public sealed class StartCoursePaymentService(IPaymentAttemptRepository attempts,IPaymentGatewayResolver gateways,TimeProvider clock)
{
    public async Task<PaymentStartResult> StartAsync(Guid authenticatedStudentId,Guid purchaseId,string providerCode,string idempotencyKey,Uri callbackBaseUri,CancellationToken ct)
    {
        if(authenticatedStudentId==Guid.Empty) throw new ArgumentException("Authenticated student required.",nameof(authenticatedStudentId));
        if(purchaseId==Guid.Empty) throw new ArgumentException("Purchase required.",nameof(purchaseId));
        ArgumentException.ThrowIfNullOrWhiteSpace(providerCode); ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentNullException.ThrowIfNull(callbackBaseUri);
        if(!callbackBaseUri.IsAbsoluteUri || callbackBaseUri.Scheme!=Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(callbackBaseUri.UserInfo) ||
            !string.IsNullOrEmpty(callbackBaseUri.Query) || !string.IsNullOrEmpty(callbackBaseUri.Fragment))
            throw new ArgumentException("Callback base URL must be an absolute HTTPS URL without user info, query or fragment.",nameof(callbackBaseUri));
        var provider=providerCode.Trim().ToLowerInvariant(); var gateway=gateways.Resolve(provider);
        if(gateway.ProviderCode!=provider) throw new InvalidOperationException("Gateway mismatch.");
        var now=clock.GetUtcNow();
        var context=await attempts.BeginAsync(purchaseId,authenticatedStudentId,provider,idempotencyKey,now,now.AddMinutes(15),ct);
        var callbackUri=new Uri($"{callbackBaseUri.AbsoluteUri.TrimEnd('/')}/{context.Attempt.Id:D}/confirm");
        if(context.Attempt.Status==PaymentAttemptStatus.Pending && context.Attempt.RedirectUrl is not null && context.Attempt.ProviderPaymentReference is not null)
            return new PaymentStartResult(context.Attempt.Id,context.Attempt.ProviderPaymentReference,new Uri(context.Attempt.RedirectUrl),context.Attempt.ExpiresAt);
        var request=new PaymentInitiationRequest(purchaseId,context.Amount,context.CurrencyCode,context.Description,callbackUri,context.Attempt.IdempotencyKey);
        // Only an explicit provider rejection is definitive. Network errors, timeouts and cancellation
        // remain Initiating because the provider may have created a checkout despite the lost response.
        PaymentInitiationResult result;
        try
        {
            result=await gateway.InitiateAsync(request,ct);
        }
        catch(PaymentGatewayRejectedException rejected)
        {
            await attempts.MarkFailedAsync(context.Attempt.Id,rejected.FailureCode,clock.GetUtcNow(),ct);
            throw;
        }
        await attempts.MarkInitiatedAsync(context.Attempt.Id,result,clock.GetUtcNow(),ct);
        return new PaymentStartResult(context.Attempt.Id,result.ProviderPaymentReference,result.RedirectUri,result.ExpiresAt);
    }
}