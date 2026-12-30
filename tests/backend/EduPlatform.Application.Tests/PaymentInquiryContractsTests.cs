using EduPlatform.Application.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class PaymentInquiryContractsTests
{
    private static PaymentVerificationResult Verified(long charged = 100, long fee = 10) =>
        new(true, "txn-1", "IRR", charged, fee, DateTimeOffset.UtcNow, null);

    [Theory]
    [InlineData(PaymentInquiryOutcome.Pending)]
    [InlineData(PaymentInquiryOutcome.DefinitelyNotPaid)]
    [InlineData(PaymentInquiryOutcome.Unknown)]
    public void NonPaidOutcomesValidateWithoutPaymentClaims(PaymentInquiryOutcome outcome)
    {
        new PaymentInquiryResult(outcome, null, "status", DateTimeOffset.UtcNow).Validate();
    }

    [Fact]
    public void PaidOutcomeRequiresVerifiedProviderResult()
    {
        var result = new PaymentInquiryResult(PaymentInquiryOutcome.Paid,
            PaymentVerificationResult.Rejected("unverified"), null, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => result.Validate());
    }

    [Fact]
    public void PaidOutcomeRejectsFeeGreaterThanCharge()
    {
        var result = new PaymentInquiryResult(PaymentInquiryOutcome.Paid, Verified(100, 101), null, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => result.Validate());
    }

    [Fact]
    public void NonPaidOutcomeRejectsPaymentClaims()
    {
        var result = new PaymentInquiryResult(PaymentInquiryOutcome.Unknown, Verified(), null, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => result.Validate());
    }

    [Fact]
    public void CompletePaidOutcomeValidates()
    {
        PaymentInquiryResult.Paid(Verified(), DateTimeOffset.UtcNow).Validate();
    }
}
