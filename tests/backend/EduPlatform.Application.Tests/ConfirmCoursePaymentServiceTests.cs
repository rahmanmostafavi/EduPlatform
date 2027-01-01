using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class ConfirmCoursePaymentServiceTests
{
    [Fact]
    public async Task VerifiesPersistedAttemptReferenceBeforeConfirming()
    {
        var attemptId=Guid.NewGuid(); var purchaseId=Guid.NewGuid();
        var context=new PaymentAttemptVerificationContext(attemptId,purchaseId,"sample","stored-provider-reference",PaymentAttemptStatus.Pending);
        var verification=new PaymentVerificationResult(true,"stored-provider-reference","XXX",8_000,200,DateTimeOffset.UtcNow,null);
        var gateway=new FakeGateway("sample",verification);
        var attempts=new FakeAttemptRepository(context);
        var confirmations=new FakeConfirmationRepository();
        var service=new ConfirmCoursePaymentService(new FakeGatewayResolver(gateway),attempts,confirmations);

        await service.ConfirmAsync(attemptId,new Dictionary<string,string>{{"status","success"},{"reference","untrusted-value"}},CancellationToken.None);

        Assert.True(gateway.WasCalled);
        Assert.Equal(purchaseId,gateway.Request!.PurchaseId);
        Assert.Equal("stored-provider-reference",gateway.Request.ProviderPaymentReference);
        Assert.Equal(attemptId,attempts.RequestedAttemptId);
        Assert.Equal(attemptId,confirmations.AttemptId);
        Assert.Same(verification,confirmations.Verification);
    }

    [Fact]
    public async Task DoesNotPersistWhenProviderRejectsPayment()
    {
        var context=CreateContext();
        var gateway=new FakeGateway("sample",PaymentVerificationResult.Rejected("not-paid"));
        var confirmations=new FakeConfirmationRepository();
        var service=new ConfirmCoursePaymentService(new FakeGatewayResolver(gateway),new FakeAttemptRepository(context),confirmations);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>service.ConfirmAsync(context.AttemptId,new Dictionary<string,string>(),CancellationToken.None));
        Assert.True(gateway.WasCalled);
        Assert.Null(confirmations.AttemptId);
    }

    [Fact]
    public async Task RejectsProviderReferenceThatDoesNotMatchPersistedAttempt()
    {
        var context=CreateContext();
        var gateway=new FakeGateway("sample",new PaymentVerificationResult(true,"different-reference","XXX",8_000,200,DateTimeOffset.UtcNow,null));
        var confirmations=new FakeConfirmationRepository();
        var service=new ConfirmCoursePaymentService(new FakeGatewayResolver(gateway),new FakeAttemptRepository(context),confirmations);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>service.ConfirmAsync(context.AttemptId,new Dictionary<string,string>(),CancellationToken.None));
        Assert.Null(confirmations.AttemptId);
    }

    [Fact]
    public async Task RejectsAttemptWithoutProviderReferenceBeforeCallingGateway()
    {
        var context=CreateContext() with { ProviderPaymentReference="" };
        var gateway=new FakeGateway("sample",PaymentVerificationResult.Rejected("unused"));
        var service=new ConfirmCoursePaymentService(new FakeGatewayResolver(gateway),new FakeAttemptRepository(context),new FakeConfirmationRepository());
        await Assert.ThrowsAsync<InvalidOperationException>(()=>service.ConfirmAsync(context.AttemptId,new Dictionary<string,string>(),CancellationToken.None));
        Assert.False(gateway.WasCalled);
    }

    [Fact]
    public async Task RejectsPaymentAttemptInTerminalFailedStateBeforeCallingProvider()
    {
        var context = CreateContext() with { Status = PaymentAttemptStatus.Failed };
        var gateway = new FakeGateway("sample", PaymentVerificationResult.Rejected("unused"));
        var confirmations = new FakeConfirmationRepository();
        var service = new ConfirmCoursePaymentService(
            new FakeGatewayResolver(gateway), new FakeAttemptRepository(context), confirmations);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync(context.AttemptId, new Dictionary<string, string>(), CancellationToken.None));

        Assert.False(gateway.WasCalled);
        Assert.Null(confirmations.AttemptId);
    }

    [Fact]
    public async Task RejectsGatewayResolverReturningDifferentProviderBeforeVerification()
    {
        var context = CreateContext();
        var gateway = new FakeGateway("different-provider", PaymentVerificationResult.Rejected("unused"));
        var confirmations = new FakeConfirmationRepository();
        var service = new ConfirmCoursePaymentService(
            new MismatchedGatewayResolver(gateway), new FakeAttemptRepository(context), confirmations);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync(context.AttemptId, new Dictionary<string, string>(), CancellationToken.None));

        Assert.False(gateway.WasCalled);
        Assert.Null(confirmations.AttemptId);
    }

    [Fact]
    public async Task RejectsIncompleteVerifiedProviderResponsesWithoutPersistingPayment()
    {
        var context = CreateContext();
        var incompleteResponses = new[]
        {
            new PaymentVerificationResult(true, null, "XXX", 8_000, 200, DateTimeOffset.UtcNow, null),
            new PaymentVerificationResult(true, "stored-provider-reference", null, 8_000, 200, DateTimeOffset.UtcNow, null),
            new PaymentVerificationResult(true, "stored-provider-reference", "XXX", null, 200, DateTimeOffset.UtcNow, null),
            new PaymentVerificationResult(true, "stored-provider-reference", "XXX", 8_000, null, DateTimeOffset.UtcNow, null),
            new PaymentVerificationResult(true, "stored-provider-reference", "XXX", 8_000, 200, null, null)
        };

        foreach (var incomplete in incompleteResponses)
        {
            var gateway = new FakeGateway("sample", incomplete);
            var confirmations = new FakeConfirmationRepository();
            var service = new ConfirmCoursePaymentService(
                new FakeGatewayResolver(gateway), new FakeAttemptRepository(context), confirmations);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.ConfirmAsync(context.AttemptId, new Dictionary<string, string>(), CancellationToken.None));

            Assert.True(gateway.WasCalled);
            Assert.Null(confirmations.AttemptId);
        }
    }

    private static PaymentAttemptVerificationContext CreateContext() =>
        new(Guid.NewGuid(),Guid.NewGuid(),"sample","stored-provider-reference",PaymentAttemptStatus.Pending);

    private sealed class FakeAttemptRepository(PaymentAttemptVerificationContext context) : IPaymentAttemptRepository
    {
        public Guid? RequestedAttemptId { get; private set; }
        public Task<PaymentAttemptStartContext> BeginAsync(Guid purchaseId,Guid studentId,string providerCode,string idempotencyKey,DateTimeOffset createdAt,DateTimeOffset expiresAt,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task MarkInitiatedAsync(Guid attemptId,PaymentInitiationResult result,DateTimeOffset initiatedAt,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task MarkFailedAsync(Guid attemptId,string failureCode,DateTimeOffset failedAt,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<PaymentAttemptVerificationContext> GetForVerificationAsync(Guid attemptId,CancellationToken cancellationToken)
        { RequestedAttemptId=attemptId; return Task.FromResult(context); }
        public Task<IReadOnlyList<PaymentAttemptInquiryContext>> ClaimDueForInquiryAsync(DateTimeOffset now,Guid leaseId,DateTimeOffset leaseUntil,int batchSize,CancellationToken cancellationToken)=>Task.FromResult<IReadOnlyList<PaymentAttemptInquiryContext>>(Array.Empty<PaymentAttemptInquiryContext>());
        public Task RecordInquiryAsync(Guid attemptId,Guid leaseId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<int> ExpireDueAsync(DateTimeOffset now,CancellationToken cancellationToken)=>Task.FromResult(0);
    }

    private sealed class FakeGateway(string providerCode,PaymentVerificationResult result) : IPaymentGateway
    {
        public string ProviderCode=>providerCode;
        public bool WasCalled { get; private set; }
        public PaymentVerificationRequest? Request { get; private set; }
        public Task<PaymentInitiationResult> InitiateAsync(PaymentInitiationRequest request,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<PaymentVerificationResult> VerifyAsync(PaymentVerificationRequest request,CancellationToken cancellationToken)
        { cancellationToken.ThrowIfCancellationRequested(); WasCalled=true; Request=request; return Task.FromResult(result); }
    }

    private sealed class MismatchedGatewayResolver(IPaymentGateway gateway) : IPaymentGatewayResolver
    {
        public IPaymentGateway Resolve(string providerCode) => gateway;
    }

    private sealed class FakeGatewayResolver(IPaymentGateway gateway) : IPaymentGatewayResolver
    { public IPaymentGateway Resolve(string providerCode)=>providerCode==gateway.ProviderCode?gateway:throw new KeyNotFoundException("Unknown payment provider."); }

    private sealed class FakeConfirmationRepository : ICoursePaymentConfirmationRepository
    {
        public Guid? AttemptId { get; private set; }
        public PaymentVerificationResult? Verification { get; private set; }
        public Task ConfirmVerifiedPaymentAsync(Guid attemptId,PaymentVerificationResult verification,CancellationToken cancellationToken)
        { cancellationToken.ThrowIfCancellationRequested(); AttemptId=attemptId; Verification=verification; return Task.CompletedTask; }
    }
}
