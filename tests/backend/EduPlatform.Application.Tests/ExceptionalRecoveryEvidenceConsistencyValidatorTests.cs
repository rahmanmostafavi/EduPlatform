using EduPlatform.Application.Identity;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class ExceptionalRecoveryEvidenceConsistencyValidatorTests
{
    [Fact]
    public void PaidPurchaseRequiresMatchingSuccessfulAttemptAndBalancedLedger()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var snapshot = Snapshot(
            [PaidPurchase(purchaseId, now)],
            [SuccessfulAttempt(purchaseId, now)],
            [BalancedLedger(purchaseId, now)]);

        Assert.Empty(ExceptionalRecoveryEvidenceConsistencyValidator.Validate(snapshot));
    }

    [Fact]
    public void FreeCompletionIsContextAndMustNotBePresentedAsPaymentEvidence()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var purchase = new RecoveryPurchaseSource(purchaseId, Guid.NewGuid(), Guid.NewGuid(), now,
            now, "IRR", 10_000, 10_000, 0, CoursePurchaseStatus.CompletedWithoutPayment,
            null, null, null, 8_000);

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(
            Snapshot([purchase], [SuccessfulAttempt(purchaseId, now)]));

        Assert.Contains(issues, issue => issue.Contains("free-completion-has-payment-evidence", StringComparison.Ordinal));
    }

    [Fact]
    public void MismatchedProviderReferenceAndUnbalancedLedgerAreRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var purchase = PaidPurchase(purchaseId, now, "expected");
        var attempt = SuccessfulAttempt(purchaseId, now, "provider-y", "other");
        var ledger = new RecoveryRevenueLedgerSource(Guid.NewGuid(), purchaseId,
            $"course-payment:{purchaseId:N}", "IRR", 100_000, 5_000, 95_000, now.AddMinutes(2),
            [
                new(1, "debit", LedgerEntryDirection.Debit, 95_000),
                new(2, "credit", LedgerEntryDirection.Credit, 90_000)
            ]);

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(
            Snapshot([purchase], [attempt], [ledger]));
        Assert.Contains(issues, issue => issue.EndsWith("payment-attempt-mismatch", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.EndsWith("ledger-lines-unbalanced", StringComparison.Ordinal));
    }

    [Fact]
    public void InvalidPriceSnapshotIsRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var purchase = new RecoveryPurchaseSource(purchaseId, Guid.NewGuid(), Guid.NewGuid(),
            now, null, "IRR", 120_000, 20_000, 99_999, CoursePurchaseStatus.PendingPayment,
            null, null, null, 8_000);

        Assert.Contains(ExceptionalRecoveryEvidenceConsistencyValidator.Validate(Snapshot([purchase])),
            issue => issue.EndsWith("purchase-price-snapshot-mismatch", StringComparison.Ordinal));
    }

    [Fact]
    public void LedgerSumOverflowFailsClosedWithExplicitIssue()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var ledger = new RecoveryRevenueLedgerSource(Guid.NewGuid(), purchaseId,
            $"course-payment:{purchaseId:N}", "IRR", 100_000, 5_000, 95_000, now.AddMinutes(2),
            [
                new(1, "debit-a", LedgerEntryDirection.Debit, long.MaxValue),
                new(2, "debit-b", LedgerEntryDirection.Debit, 1),
                new(3, "credit", LedgerEntryDirection.Credit, 95_000)
            ]);

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(
            Snapshot([PaidPurchase(purchaseId, now)], [SuccessfulAttempt(purchaseId, now)], [ledger]));
        Assert.Contains(issues, issue => issue.EndsWith("ledger-lines-overflow", StringComparison.Ordinal));
    }

    [Fact]
    public void OrphanAttemptAndLedgerAreRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var orphanPurchaseId = Guid.NewGuid();
        var attempt = SuccessfulAttempt(orphanPurchaseId, now);
        var ledger = BalancedLedger(orphanPurchaseId, now);

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(
            Snapshot([], [attempt], [ledger]));

        Assert.Contains(issues, issue => issue.EndsWith("orphan-payment-attempt", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.EndsWith("orphan-ledger-record", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateAttemptIdsAndImpossibleAttemptChronologyAreRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var purchaseId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var first = new RecoveryPaymentAttemptSource(attemptId, purchaseId, "provider-x", "txn",
            PaymentAttemptStatus.Succeeded, now, now.AddMinutes(5), now.AddMinutes(2),
            now.AddMinutes(1), 1, now.AddMinutes(3), "Paid");
        var duplicate = first with { PurchaseId = Guid.NewGuid() };

        var issues = ExceptionalRecoveryEvidenceConsistencyValidator.Validate(
            Snapshot([], [first, duplicate]));

        Assert.Contains(issues, issue => issue.EndsWith("duplicate-attempt-record", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.EndsWith("invalid-payment-attempt-chronology", StringComparison.Ordinal));
    }

    private static RecoveryPurchaseSource PaidPurchase(Guid id, DateTimeOffset now, string reference = "txn-123") =>
        new(id, Guid.NewGuid(), Guid.NewGuid(), now, now.AddMinutes(2), "IRR",
            120_000, 20_000, 100_000, CoursePurchaseStatus.Paid, "provider-x", reference, 5_000, 8_000);

    private static RecoveryPaymentAttemptSource SuccessfulAttempt(
        Guid purchaseId, DateTimeOffset now, string provider = "provider-x", string reference = "txn-123") =>
        new(Guid.NewGuid(), purchaseId, provider, reference, PaymentAttemptStatus.Succeeded,
            now, now.AddMinutes(5), now, now.AddMinutes(1), 1, now.AddMinutes(1), "Paid");

    private static RecoveryRevenueLedgerSource BalancedLedger(Guid purchaseId, DateTimeOffset now) =>
        new(Guid.NewGuid(), purchaseId, $"course-payment:{purchaseId:N}", "IRR",
            100_000, 5_000, 95_000, now.AddMinutes(2),
            [
                new(1, "course-revenue-clearing", LedgerEntryDirection.Debit, 95_000),
                new(2, "teacher-payable", LedgerEntryDirection.Credit, 76_000),
                new(3, "platform-revenue", LedgerEntryDirection.Credit, 19_000)
            ]);

    private static ExceptionalRecoverySourceSnapshot Snapshot(
        IReadOnlyList<RecoveryPurchaseSource> purchases,
        IReadOnlyList<RecoveryPaymentAttemptSource>? attempts = null,
        IReadOnlyList<RecoveryRevenueLedgerSource>? ledger = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), purchases,
            attempts ?? [], ledger ?? [], [], []);
}
