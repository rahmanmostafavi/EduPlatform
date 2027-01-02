using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Identity;

/// <summary>
/// Deterministic consistency checks for payment evidence. A claimant-supplied
/// reference is never treated as proof; paid purchases must reconcile to server records.
/// </summary>
public static class ExceptionalRecoveryEvidenceConsistencyValidator
{
    public static IReadOnlyList<string> Validate(ExceptionalRecoverySourceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        if (snapshot.CaseId == Guid.Empty || snapshot.StudentAccountId == Guid.Empty)
            issues.Add("snapshot-identity-missing");

        var purchaseIds = snapshot.Purchases.Select(item => item.PurchaseId).ToHashSet();
        foreach (var duplicate in snapshot.Purchases.GroupBy(item => item.PurchaseId).Where(group => group.Count() > 1))
            issues.Add($"purchase:{duplicate.Key:N}:duplicate-purchase-record");

        foreach (var duplicate in snapshot.PaymentAttempts.GroupBy(item => item.AttemptId).Where(group => group.Count() > 1))
            issues.Add($"attempt:{duplicate.Key:N}:duplicate-attempt-record");
        foreach (var attempt in snapshot.PaymentAttempts)
        {
            var prefix = $"attempt:{attempt.AttemptId:N}:";
            if (!purchaseIds.Contains(attempt.PurchaseId))
                issues.Add(prefix + "orphan-payment-attempt");
            if (attempt.ExpiresAt < attempt.CreatedAt ||
                attempt.InitiatedAt is DateTimeOffset initiatedAt && initiatedAt < attempt.CreatedAt ||
                attempt.SucceededAt is DateTimeOffset succeededAt &&
                    (succeededAt < attempt.CreatedAt || attempt.InitiatedAt is DateTimeOffset start && succeededAt < start) ||
                attempt.InquiryCount < 0 ||
                attempt.LastInquiryAt is DateTimeOffset lastInquiryAt &&
                    (lastInquiryAt < attempt.CreatedAt || attempt.InquiryCount == 0))
                issues.Add(prefix + "invalid-payment-attempt-chronology");
        }

        foreach (var duplicate in snapshot.RevenueLedger.GroupBy(item => item.LedgerId).Where(group => group.Count() > 1))
            issues.Add($"ledger:{duplicate.Key:N}:duplicate-ledger-record");
        foreach (var ledger in snapshot.RevenueLedger.Where(item => !purchaseIds.Contains(item.PurchaseId)))
            issues.Add($"ledger:{ledger.LedgerId:N}:orphan-ledger-record");

        foreach (var purchase in snapshot.Purchases)
        {
            var prefix = $"purchase:{purchase.PurchaseId:N}:";
            var attempts = snapshot.PaymentAttempts
                .Where(item => item.PurchaseId == purchase.PurchaseId).ToArray();
            var ledgerEntries = snapshot.RevenueLedger
                .Where(item => item.PurchaseId == purchase.PurchaseId).ToArray();

            if (purchase.ListPriceToman <= 0 ||
                purchase.DiscountToman < 0 ||
                purchase.DiscountToman > purchase.ListPriceToman ||
                purchase.AmountDueToman != purchase.ListPriceToman - purchase.DiscountToman)
                issues.Add(prefix + "purchase-price-snapshot-mismatch");

            if (purchase.CompletedAt is DateTimeOffset completedAt && completedAt < purchase.CreatedAt)
                issues.Add(prefix + "completion-before-purchase");

            if (purchase.Status == CoursePurchaseStatus.CompletedWithoutPayment)
            {
                if (purchase.AmountDueToman != 0 || purchase.CompletedAt is null)
                    issues.Add(prefix + "free-completion-state-mismatch");
                if (attempts.Any(item => item.Status == PaymentAttemptStatus.Succeeded) || ledgerEntries.Length != 0)
                    issues.Add(prefix + "free-completion-has-payment-evidence");
                continue;
            }

            if (purchase.Status != CoursePurchaseStatus.Paid)
            {
                if (ledgerEntries.Length != 0)
                    issues.Add(prefix + "non-paid-purchase-has-ledger");
                continue;
            }

            if (purchase.AmountDueToman <= 0 || purchase.CompletedAt is null)
                issues.Add(prefix + "paid-purchase-state-mismatch");

            var successful = attempts.Where(item => item.Status == PaymentAttemptStatus.Succeeded).ToArray();
            if (successful.Length != 1)
            {
                issues.Add(prefix + "expected-exactly-one-successful-attempt");
            }
            else
            {
                var attempt = successful[0];
                if (string.IsNullOrWhiteSpace(purchase.PaymentProviderCode) ||
                    !string.Equals(attempt.ProviderCode, purchase.PaymentProviderCode, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(purchase.ProviderTransactionReference) ||
                    !string.Equals(attempt.ProviderPaymentReference, purchase.ProviderTransactionReference, StringComparison.Ordinal) ||
                    attempt.SucceededAt is not DateTimeOffset succeededAt ||
                    attempt.CreatedAt < purchase.CreatedAt ||
                    succeededAt < attempt.CreatedAt ||
                    purchase.CompletedAt is DateTimeOffset completed && completed < succeededAt)
                    issues.Add(prefix + "payment-attempt-mismatch");
            }

            if (ledgerEntries.Length != 1)
            {
                issues.Add(prefix + "expected-exactly-one-ledger-entry");
                continue;
            }

            var ledger = ledgerEntries[0];
            if (purchase.GatewayFeeToman is not long fee ||
                ledger.CurrencyCode != purchase.CurrencyCode ||
                ledger.GrossToman != purchase.AmountDueToman ||
                ledger.GatewayFeeToman != fee ||
                fee < 0 || fee > purchase.AmountDueToman ||
                ledger.NetToman != purchase.AmountDueToman - fee ||
                ledger.SourceReference != $"course-payment:{purchase.PurchaseId:N}" ||
                ledger.PostedAt < purchase.CreatedAt)
                issues.Add(prefix + "ledger-header-mismatch");

            if (ledger.Lines.Count < 2 || ledger.Lines.Any(line => line.AmountToman < 0))
            {
                issues.Add(prefix + "ledger-lines-unbalanced");
                continue;
            }

            if (!TrySum(ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Debit)
                    .Select(line => line.AmountToman), out var debit) ||
                !TrySum(ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Credit)
                    .Select(line => line.AmountToman), out var credit))
            {
                issues.Add(prefix + "ledger-lines-overflow");
                continue;
            }

            if (debit != credit || debit != ledger.NetToman)
                issues.Add(prefix + "ledger-lines-unbalanced");
        }

        return issues;
    }

    private static bool TrySum(IEnumerable<long> values, out long total)
    {
        total = 0;
        try
        {
            foreach (var value in values)
                total = checked(total + value);
            return true;
        }
        catch (OverflowException)
        {
            total = 0;
            return false;
        }
    }
}
