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

        foreach (var purchase in snapshot.Purchases)
        {
            var attempts = snapshot.PaymentAttempts
                .Where(item => item.PurchaseId == purchase.PurchaseId).ToArray();
            var ledgerEntries = snapshot.RevenueLedger
                .Where(item => item.PurchaseId == purchase.PurchaseId).ToArray();

            if (purchase.Status == CoursePurchaseStatus.CompletedWithoutPayment)
            {
                if (attempts.Any(item => item.Status == PaymentAttemptStatus.Succeeded) || ledgerEntries.Length != 0)
                    issues.Add($"purchase:{purchase.PurchaseId:N}:free-completion-has-payment-evidence");
                continue;
            }

            if (purchase.Status != CoursePurchaseStatus.Paid)
                continue;

            var successful = attempts.Where(item => item.Status == PaymentAttemptStatus.Succeeded).ToArray();
            if (successful.Length != 1)
            {
                issues.Add($"purchase:{purchase.PurchaseId:N}:expected-exactly-one-successful-attempt");
            }
            else
            {
                var attempt = successful[0];
                if (string.IsNullOrWhiteSpace(purchase.PaymentProviderCode) ||
                    !string.Equals(attempt.ProviderCode, purchase.PaymentProviderCode, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(purchase.ProviderTransactionReference) ||
                    !string.Equals(attempt.ProviderPaymentReference, purchase.ProviderTransactionReference, StringComparison.Ordinal) ||
                    attempt.SucceededAt is null)
                    issues.Add($"purchase:{purchase.PurchaseId:N}:payment-attempt-mismatch");
            }

            if (ledgerEntries.Length != 1)
            {
                issues.Add($"purchase:{purchase.PurchaseId:N}:expected-exactly-one-ledger-entry");
                continue;
            }

            var ledger = ledgerEntries[0];
            if (purchase.GatewayFeeToman is not long fee ||
                ledger.CurrencyCode != purchase.CurrencyCode ||
                ledger.GrossToman != purchase.AmountDueToman ||
                ledger.GatewayFeeToman != fee ||
                fee < 0 || fee > purchase.AmountDueToman ||
                ledger.NetToman != purchase.AmountDueToman - fee ||
                ledger.SourceReference != $"course-payment:{purchase.PurchaseId:N}")
            {
                issues.Add($"purchase:{purchase.PurchaseId:N}:ledger-header-mismatch");
            }

            var debit = ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Debit)
                .Aggregate(0L, (total, line) => checked(total + line.AmountToman));
            var credit = ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Credit)
                .Aggregate(0L, (total, line) => checked(total + line.AmountToman));
            if (ledger.Lines.Count < 2 || ledger.Lines.Any(line => line.AmountToman < 0) || debit != credit ||
                debit != ledger.NetToman)
                issues.Add($"purchase:{purchase.PurchaseId:N}:ledger-lines-unbalanced");
        }

        return issues;
    }
}
