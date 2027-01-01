using EduPlatform.Application.Identity;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class ExceptionalRecoveryEvidenceConsistencyValidatorTests
{
    [Fact]
    public void PaidPurchaseRequiresMatchingSuccessfulAttemptAndBalancedLedger()
    {
        var purchaseId = Guid.NewGuid();
        var snapshot = Snapshot(
            new RecoveryPurchaseSource(purchaseId, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow, "IRR", 120_000, 20_000, 100_000, CoursePurchaseStatus.Paid,
                "provider-x", "txn-123", 5_000, 8_000),
            new RecoveryPaymentAttemptSource(Guid.NewGuid(), purchaseId, "provider-x", "txn-123",
                PaymentAttemptStatus.Succeeded, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5),
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, DateTimeOffset.UtcNow, "Paid"),
            new RecoveryRevenueLedgerSource(Guid.NewGuid(), purchaseId, $"course-payment:{purchaseId:N}",
                "IRR", 100_000, 5_000, 95_000, DateTimeOffset.UtcNow,
                [
                    new(1, "course-revenue-clearing", LedgerEntryDirection.Debit, 95_000),
                    new(2, "teacher-payable", LedgerEntryDirection.Credit, 76_000),
                    new(3, "platform-revenue", LedgerEntryDirection.Credit, 19_000)
                ]));

        Assert.Empty(ExceptionalRecoveryEvidenceConsistencyValidator.Validate(snapshot));
    }

    [Fact]
    public void FreeCompletionIsContextAndMustNotBePresentedAsPaymentEvidence()
    {
        var purchaseId = Guid.NewGuid();
        var snapshot = Snapshot(
            new RecoveryPurchaseSource(purchaseId, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow, "IRR", 10_000, 10_000, 0, CoursePurchaseStatus.CompletedWithoutPayment,
                null, null, null, 8_000),
            new RecoveryPaymentAttemptSource(Guid.NewGuid(), purchaseId, "provider-x", "txn",
                PaymentAttemptStatus.Succeeded, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5),
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, DateTimeOffset.UtcNow, "Paid"));

        Assert.Contains(ExceptionalRecoveryEvidenceConsistencyValidator.Validate(snapshot),
            issue => issue.Contains("free-completion-has-payment-evidence", StringComparison.Ordinal));
    }

    [Fact]
    public void MismatchedProviderReferenceAndUnbalancedLedgerAreRejected()
    {
        var purchaseId = Guid.NewGuid();
        var snapshot = Snapshot(
            new RecoveryPurchaseSource(purchaseId, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow, "IRR", 120_000, 20_000, 100_000, CoursePurchaseStatus.Paid,
                "provider-x", "expected", 5_000, 8_000),
            new RecoveryPaymentAttemptSource(Guid.NewGuid(), purchaseId, "provider-y", "other",
                PaymentAttemptStatus.Succeeded, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5),
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, DateTimeOffset.UtcNow, "Paid"),
            new RecoveryRevenueLedgerSource(Guid.NewGuid(), purchaseId, $"course-payment:{purchaseId:N}",
                "IRR", 100_000, 5_000, 95_000, DateTimeOffset.UtcNow,
                [
                    new(1, "debit", LedgerEntryDirection.Debit, 95_000),
                    new(2, "credit", LedgerEntryDirection.Credit, 90_000)
                ]));

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(snapshot);
        Assert.Contains(issues, issue => issue.EndsWith("payment-attempt-mismatch", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.EndsWith("ledger-lines-unbalanced", StringComparison.Ordinal));
    }

    private static ExceptionalRecoverySourceSnapshot Snapshot(
        RecoveryPurchaseSource purchase,
        RecoveryPaymentAttemptSource? attempt = null,
        RecoveryRevenueLedgerSource? ledger = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), [purchase],
            attempt is null ? [] : [attempt],
            ledger is null ? [] : [ledger], [], []);
}
