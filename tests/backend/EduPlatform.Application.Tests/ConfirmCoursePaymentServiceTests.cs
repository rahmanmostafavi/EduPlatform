using EduPlatform.Application.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class ConfirmCoursePaymentServiceTests
{
    [Fact]
    public async Task VerifiesWithConfiguredGatewayBeforePersistingConfirmation()
    {
        var verification = new PaymentVerificationResult(
            true, "provider-tx-123", "XXX", 8_000, 200, DateTimeOffset.UtcNow, null);
        var gateway = new FakeGateway("sample", verification);
        var confirmations = new FakeConfirmationRepository();
        var service = new ConfirmCoursePaymentService(
            new FakeGatewayResolver(gateway), confirmations);
        var request = new PaymentVerificationRequest(
            Guid.NewGuid(), "untrusted-callback-reference",
            new Dictionary<string, string> { ["status"] = "success" });

        await service.ConfirmAsync("sample", request, CancellationToken.None);

        Assert.True(gateway.WasCalled);
        Assert.Equal(request.PurchaseId, confirmations.PurchaseId);
        Assert.Equal("sample", confirmations.ProviderCode);
        Assert.Same(verification, confirmations.Verification);
    }

    [Fact]
    public async Task DoesNotPersistWhenProviderRejectsPayment()
    {
        var gateway = new FakeGateway("sample", PaymentVerificationResult.Rejected("not-paid"));
        var confirmations = new FakeConfirmationRepository();
        var service = new ConfirmCoursePaymentService(
            new FakeGatewayResolver(gateway), confirmations);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync("sample",
                new PaymentVerificationRequest(Guid.NewGuid(), "callback-ref",
                    new Dictionary<string, string>()),
                CancellationToken.None));

        Assert.True(gateway.WasCalled);
        Assert.Null(confirmations.PurchaseId);
    }

    [Fact]
    public async Task RejectsIncompleteVerifiedResponse()
    {
        var gateway = new FakeGateway("sample",
            new PaymentVerificationResult(true, null, "XXX", 8_000, 200, DateTimeOffset.UtcNow, null));
        var confirmations = new FakeConfirmationRepository();
        var service = new ConfirmCoursePaymentService(
            new FakeGatewayResolver(gateway), confirmations);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync("sample",
                new PaymentVerificationRequest(Guid.NewGuid(), "callback-ref",
                    new Dictionary<string, string>()),
                CancellationToken.None));

        Assert.Null(confirmations.PurchaseId);
    }

    private sealed class FakeGateway(string providerCode, PaymentVerificationResult result) : IPaymentGateway
    {
        public string ProviderCode => providerCode;
        public bool WasCalled { get; private set; }

        public Task<PaymentInitiationResult> InitiateAsync(
            PaymentInitiationRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PaymentVerificationResult> VerifyAsync(
            PaymentVerificationRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WasCalled = true;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeGatewayResolver(IPaymentGateway gateway) : IPaymentGatewayResolver
    {
        public IPaymentGateway Resolve(string providerCode) =>
            providerCode == gateway.ProviderCode
                ? gateway
                : throw new KeyNotFoundException("Unknown payment provider.");
    }

    private sealed class FakeConfirmationRepository : ICoursePaymentConfirmationRepository
    {
        public Guid? PurchaseId { get; private set; }
        public string? ProviderCode { get; private set; }
        public PaymentVerificationResult? Verification { get; private set; }

        public Task ConfirmVerifiedPaymentAsync(
            Guid purchaseId,
            string providerCode,
            PaymentVerificationResult verification,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PurchaseId = purchaseId;
            ProviderCode = providerCode;
            Verification = verification;
            return Task.CompletedTask;
        }
    }
}
