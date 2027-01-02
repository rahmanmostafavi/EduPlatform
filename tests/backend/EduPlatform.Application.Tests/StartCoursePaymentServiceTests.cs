using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class StartCoursePaymentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task StartsCheckoutUsingPersistedPurchaseAmountAndCurrency()
    {
        var purchaseId=Guid.NewGuid();
        var attempt=PaymentAttempt.Create(purchaseId,"gateway-x","idem-1",Now,Now.AddMinutes(15));
        var repository=new FakeAttemptRepository(new PaymentAttemptStartContext(attempt,8_500,"XXX","Course title"));
        var gateway=new FakeGateway();
        var service=new StartCoursePaymentService(repository,new FakeResolver(gateway),new FixedTimeProvider(Now));
        var result=await service.StartAsync(Guid.NewGuid(),purchaseId,"gateway-x","idem-1",new Uri("https://platform.example/api/v1/payments/attempts"),CancellationToken.None);
        Assert.Equal(8_500,gateway.Request!.Amount);
        Assert.Equal("XXX",gateway.Request.CurrencyCode);
        Assert.Equal(purchaseId,gateway.Request.PurchaseId);
        Assert.Equal("idem-1",gateway.Request.IdempotencyKey);
        Assert.Equal("provider-ref-1",result.ProviderPaymentReference);
        Assert.Equal(attempt.Id,result.AttemptId);
        Assert.Equal($"https://platform.example/api/v1/payments/attempts/{attempt.Id:D}/confirm",gateway.Request.CallbackUri.AbsoluteUri);
        Assert.Equal(attempt.Id,repository.MarkedAttemptId);
        Assert.Equal(Now.AddMinutes(8),repository.MarkedResult!.ExpiresAt);
    }

    [Fact]
    public async Task ReusesExistingPendingCheckoutWithoutCallingProviderAgain()
    {
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"gateway-x","idem-1",Now,Now.AddMinutes(15));
        attempt.MarkInitiated("existing-ref",new Uri("https://gateway.example/checkout/123"),Now.AddMinutes(1),Now.AddMinutes(7));
        var repository=new FakeAttemptRepository(new PaymentAttemptStartContext(attempt,8_500,"XXX","Course title"));
        var gateway=new FakeGateway();
        var service=new StartCoursePaymentService(repository,new FakeResolver(gateway),new FixedTimeProvider(Now));
        var result=await service.StartAsync(Guid.NewGuid(),attempt.CoursePurchaseId,"gateway-x","idem-1",new Uri("https://platform.example/api/v1/payments/attempts"),CancellationToken.None);
        Assert.Equal("existing-ref",result.ProviderPaymentReference);
        Assert.Equal(attempt.Id,result.AttemptId);
        Assert.Equal(Now.AddMinutes(7),result.ExpiresAt);
        Assert.Null(gateway.Request);
        Assert.Null(repository.MarkedAttemptId);
    }

    [Fact]
    public async Task ExplicitProviderRejectionMarksAttemptFailed()
    {
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"gateway-x","idem-1",Now,Now.AddMinutes(15));
        var repository=new FakeAttemptRepository(new PaymentAttemptStartContext(attempt,8_500,"XXX","Course title"));
        var gateway=new FakeGateway { InitiationException=new PaymentGatewayRejectedException("declined") };
        var service=new StartCoursePaymentService(repository,new FakeResolver(gateway),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<PaymentGatewayRejectedException>(()=>service.StartAsync(Guid.NewGuid(),attempt.CoursePurchaseId,"gateway-x","idem-1",new Uri("https://platform.example/api/v1/payments/attempts"),CancellationToken.None));
        Assert.Equal(attempt.Id,repository.FailedAttemptId);
        Assert.Equal("declined",repository.FailureCode);
        Assert.Equal(PaymentAttemptStatus.Failed,attempt.Status);
    }

    [Fact]
    public async Task AmbiguousNetworkFailureLeavesAttemptInitiating()
    {
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"gateway-x","idem-1",Now,Now.AddMinutes(15));
        var repository=new FakeAttemptRepository(new PaymentAttemptStartContext(attempt,8_500,"XXX","Course title"));
        var gateway=new FakeGateway { InitiationException=new TimeoutException("ambiguous transport failure") };
        var service=new StartCoursePaymentService(repository,new FakeResolver(gateway),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<TimeoutException>(()=>service.StartAsync(Guid.NewGuid(),attempt.CoursePurchaseId,"gateway-x","idem-1",new Uri("https://platform.example/api/v1/payments/attempts"),CancellationToken.None));
        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
        Assert.Null(repository.FailedAttemptId);
    }

    [Fact]
    public async Task RejectsNonHttpsCallbackBeforePersistingAttemptOrCallingGateway()
    {
        var repository=new FakeAttemptRepository(null);
        var gateway=new FakeGateway();
        var service=new StartCoursePaymentService(repository,new FakeResolver(gateway),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.StartAsync(Guid.NewGuid(),Guid.NewGuid(),"gateway-x","idem-1",new Uri("http://platform.example/callback"),CancellationToken.None));
        Assert.Equal(0,repository.BeginCalls);
        Assert.Null(gateway.Request);
    }

    [Fact]
    public async Task RejectsCallbackBaseUrlWithQueryOrFragment()
    {
        var repository=new FakeAttemptRepository(null);
        var service=new StartCoursePaymentService(repository,new FakeResolver(new FakeGateway()),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.StartAsync(Guid.NewGuid(),Guid.NewGuid(),"gateway-x","idem-1",new Uri("https://platform.example/callback?unsafe=1"),CancellationToken.None));
        Assert.Equal(0,repository.BeginCalls);
    }

    [Fact]
    public async Task RejectsCallbackBaseUrlContainingUserInfo()
    {
        var repository=new FakeAttemptRepository(null);
        var service=new StartCoursePaymentService(repository,new FakeResolver(new FakeGateway()),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.StartAsync(Guid.NewGuid(),Guid.NewGuid(),"gateway-x","idem-1",new Uri("https://user:secret@platform.example/callback"),CancellationToken.None));
        Assert.Equal(0,repository.BeginCalls);
    }

    [Fact]
    public async Task RejectsEmptyAuthenticatedStudentId()
    {
        var repository=new FakeAttemptRepository(null);
        var service=new StartCoursePaymentService(repository,new FakeResolver(new FakeGateway()),new FixedTimeProvider(Now));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.StartAsync(Guid.Empty,Guid.NewGuid(),"gateway-x","idem-1",new Uri("https://platform.example/api/v1/payments/attempts"),CancellationToken.None));
        Assert.Equal(0,repository.BeginCalls);
    }

    private sealed class FakeAttemptRepository(PaymentAttemptStartContext? context) : IPaymentAttemptRepository
    {
        public int BeginCalls { get; private set; }
        public Guid? MarkedAttemptId { get; private set; }
        public PaymentInitiationResult? MarkedResult { get; private set; }
        public Guid? FailedAttemptId { get; private set; }
        public string? FailureCode { get; private set; }

        public Task<PaymentAttemptStartContext> BeginAsync(Guid purchaseId,Guid studentId,string providerCode,string idempotencyKey,DateTimeOffset createdAt,DateTimeOffset expiresAt,CancellationToken cancellationToken)
        { BeginCalls++; return Task.FromResult(context ?? throw new InvalidOperationException("No attempt context configured.")); }

        public Task MarkInitiatedAsync(Guid attemptId,PaymentInitiationResult result,DateTimeOffset initiatedAt,CancellationToken cancellationToken)
        {
            MarkedAttemptId=attemptId; MarkedResult=result;
            context!.Attempt.MarkInitiated(result.ProviderPaymentReference,result.RedirectUri,initiatedAt,result.ExpiresAt);
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(Guid attemptId,string failureCode,DateTimeOffset failedAt,CancellationToken cancellationToken)
        {
            FailedAttemptId=attemptId; FailureCode=failureCode; context!.Attempt.MarkFailed(failureCode,failedAt);
            return Task.CompletedTask;
        }

        public Task<PaymentAttemptVerificationContext> GetForVerificationAsync(Guid attemptId,CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<PaymentAttemptInquiryContext>> ClaimDueForInquiryAsync(DateTimeOffset now,Guid leaseId,DateTimeOffset leaseUntil,int batchSize,CancellationToken cancellationToken)=>Task.FromResult<IReadOnlyList<PaymentAttemptInquiryContext>>(Array.Empty<PaymentAttemptInquiryContext>());
        public Task RecordInquiryAsync(Guid attemptId,Guid leaseId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<int> ExpireDueAsync(DateTimeOffset now,CancellationToken cancellationToken)=>Task.FromResult(0);
    }

    private sealed class FakeGateway : IPaymentGateway
    {
        public string ProviderCode=>"gateway-x";
        public PaymentInitiationRequest? Request { get; private set; }
        public Exception? InitiationException { get; init; }
        public Task<PaymentInitiationResult> InitiateAsync(PaymentInitiationRequest request,CancellationToken cancellationToken)
        {
            Request=request;
            if(InitiationException is not null) throw InitiationException;
            return Task.FromResult(new PaymentInitiationResult("provider-ref-1",new Uri("https://gateway.example/checkout/123"),Now.AddMinutes(8)));
        }
        public Task<PaymentVerificationResult> VerifyAsync(PaymentVerificationRequest request,CancellationToken cancellationToken)=>
            Task.FromResult(PaymentVerificationResult.Rejected("not-used"));
    }

    private sealed class FakeResolver(IPaymentGateway gateway) : IPaymentGatewayResolver
    { public IPaymentGateway Resolve(string providerCode)=>providerCode==gateway.ProviderCode?gateway:throw new KeyNotFoundException(providerCode); }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    { public override DateTimeOffset GetUtcNow()=>now; }
}
