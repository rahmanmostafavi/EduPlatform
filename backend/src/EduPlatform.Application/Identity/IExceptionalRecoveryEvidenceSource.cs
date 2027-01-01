using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Privacy-minimized, read-only source records for exceptional account recovery.</summary>
public interface IExceptionalRecoveryEvidenceSource
{
    Task<ExceptionalRecoverySourceSnapshot?> ReadForCaseAsync(Guid caseId, CancellationToken cancellationToken);
}

public sealed record ExceptionalRecoverySourceSnapshot(
    Guid CaseId,
    Guid StudentAccountId,
    IReadOnlyList<RecoveryPurchaseSource> Purchases,
    IReadOnlyList<RecoveryPaymentAttemptSource> PaymentAttempts,
    IReadOnlyList<RecoveryRevenueLedgerSource> RevenueLedger,
    IReadOnlyList<RecoverySessionSource> Sessions,
    IReadOnlyList<RecoverySecurityEventSource> SecurityEvents);

public sealed record RecoveryPurchaseSource(
    Guid PurchaseId, Guid CourseId, Guid CourseVersionId, DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt, string CurrencyCode, long ListPriceToman,
    long DiscountToman, long AmountDueToman, CoursePurchaseStatus Status,
    string? PaymentProviderCode, string? ProviderTransactionReference, long? GatewayFeeToman,
    int? TeacherRevenueShareBasisPoints);

public sealed record RecoveryPaymentAttemptSource(
    Guid AttemptId, Guid PurchaseId, string ProviderCode, string? ProviderPaymentReference,
    PaymentAttemptStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    DateTimeOffset? InitiatedAt, DateTimeOffset? SucceededAt, int InquiryCount,
    DateTimeOffset? LastInquiryAt, string? LastInquiryOutcome);

public sealed record RecoveryRevenueLedgerSource(
    Guid LedgerId, Guid PurchaseId, string SourceReference, string CurrencyCode,
    long GrossToman, long GatewayFeeToman, long NetToman, DateTimeOffset PostedAt,
    IReadOnlyList<RecoveryRevenueLedgerLineSource> Lines);

public sealed record RecoveryRevenueLedgerLineSource(
    int LineNumber, string AccountCode, LedgerEntryDirection Direction, long AmountToman);

public sealed record RecoverySessionSource(
    Guid SessionId, DateTimeOffset CreatedAt, DateTimeOffset LastActivityAt,
    DateTimeOffset RefreshTokenExpiresAt, DateTimeOffset? RevokedAt,
    bool HasDeviceLabel);

public sealed record RecoverySecurityEventSource(
    Guid EventId, DateTimeOffset OccurredAt, string EventType, string Outcome);
