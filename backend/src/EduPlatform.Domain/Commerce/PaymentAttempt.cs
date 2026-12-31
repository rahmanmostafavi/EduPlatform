namespace EduPlatform.Domain.Commerce;

public sealed class PaymentAttempt
{
    private PaymentAttempt() { }
    private PaymentAttempt(Guid id, Guid purchaseId, string provider, string key, DateTimeOffset created, DateTimeOffset expires)
    {
        Id=id;
        CoursePurchaseId=purchaseId;
        ProviderCode=provider;
        IdempotencyKey=key;
        CreatedAt=created;
        ExpiresAt=expires;
        Status=PaymentAttemptStatus.Initiating;
        NextInquiryAt=created.AddMinutes(1);
    }
    public Guid Id { get; private set; }
    public Guid CoursePurchaseId { get; private set; }
    public string ProviderCode { get; private set; } = null!;
    public string IdempotencyKey { get; private set; } = null!;
    public string? ProviderPaymentReference { get; private set; }
    public string? RedirectUrl { get; private set; }
    public PaymentAttemptStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? InitiatedAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }
    public DateTimeOffset? SucceededAt { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset? NextInquiryAt { get; private set; }
    public DateTimeOffset? LastInquiryAt { get; private set; }
    public int InquiryCount { get; private set; }
    public string? LastInquiryOutcome { get; private set; }
    public string? LastInquiryErrorCode { get; private set; }
    public Guid? InquiryLeaseId { get; private set; }
    public DateTimeOffset? InquiryLeaseUntil { get; private set; }

    public static PaymentAttempt Create(Guid purchaseId,string provider,string key,DateTimeOffset created,DateTimeOffset expires)
    {
        if(purchaseId==Guid.Empty) throw new ArgumentException("Purchase is required.",nameof(purchaseId));
        ArgumentException.ThrowIfNullOrWhiteSpace(provider); ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var p=provider.Trim().ToLowerInvariant(); var k=key.Trim();
        if(p.Length>40 || k.Length>100) throw new ArgumentException("Provider or idempotency key is too long.");
        if(expires<=created) throw new ArgumentOutOfRangeException(nameof(expires));
        return new PaymentAttempt(Guid.NewGuid(),purchaseId,p,k,created,expires);
    }

    public void MarkInitiated(string reference,Uri redirect,DateTimeOffset at,DateTimeOffset? providerExpiresAt=null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference); ArgumentNullException.ThrowIfNull(redirect);
        if(reference.Trim().Length>200) throw new ArgumentException("Provider reference is too long.",nameof(reference));
        if(!redirect.IsAbsoluteUri || redirect.Scheme!=Uri.UriSchemeHttps) throw new ArgumentException("Redirect must use HTTPS.",nameof(redirect));
        if(providerExpiresAt is not null && providerExpiresAt<=at) throw new ArgumentOutOfRangeException(nameof(providerExpiresAt));
        if(Status==PaymentAttemptStatus.Pending && ProviderPaymentReference==reference.Trim() && RedirectUrl==redirect.AbsoluteUri &&
            (providerExpiresAt is null || ExpiresAt==providerExpiresAt.Value)) return;
        if(Status!=PaymentAttemptStatus.Initiating) throw new InvalidOperationException("Attempt is not initiating.");
        ProviderPaymentReference=reference.Trim(); RedirectUrl=redirect.AbsoluteUri; InitiatedAt=at;
        if(providerExpiresAt is not null) ExpiresAt=providerExpiresAt.Value;
        Status=PaymentAttemptStatus.Pending;
        NextInquiryAt=ExpiresAt;
        ClearInquiryLease();
    }

    public void MarkFailed(string code,DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if(Status!=PaymentAttemptStatus.Initiating) throw new InvalidOperationException("Attempt is not initiating.");
        var value=code.Trim(); FailureCode=value[..Math.Min(value.Length,100)]; FailedAt=at; Status=PaymentAttemptStatus.Failed;
        NextInquiryAt=null;
        ClearInquiryLease();
    }

    public void MarkSucceeded(string verifiedReference,DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifiedReference);
        var reference=verifiedReference.Trim();
        if(ProviderPaymentReference is null && Status==PaymentAttemptStatus.Initiating)
            ProviderPaymentReference=reference;
        else if(!string.Equals(ProviderPaymentReference,reference,StringComparison.Ordinal))
            throw new InvalidOperationException("Verified transaction does not match this payment attempt.");
        if(Status==PaymentAttemptStatus.Succeeded) return;
        if(Status is not (PaymentAttemptStatus.Initiating or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Expired))
            throw new InvalidOperationException("Attempt cannot be completed from its current state.");
        SucceededAt=at; Status=PaymentAttemptStatus.Succeeded; NextInquiryAt=null;
        ClearInquiryLease();
    }

    public void Expire(DateTimeOffset at)
    {
        if(Status!=PaymentAttemptStatus.Pending || at<ExpiresAt) throw new InvalidOperationException("Attempt cannot expire yet.");
        Status=PaymentAttemptStatus.Expired;
        NextInquiryAt=at;
    }

    public void AssignInquiryLease(Guid leaseId,DateTimeOffset leaseUntil)
    {
        if(leaseId==Guid.Empty) throw new ArgumentException("Inquiry lease is required.",nameof(leaseId));
        if(leaseUntil<=DateTimeOffset.UtcNow) throw new ArgumentOutOfRangeException(nameof(leaseUntil));
        if(Status is not (PaymentAttemptStatus.Initiating or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Expired))
            throw new InvalidOperationException("Only non-terminal payment attempts can be leased.");
        InquiryLeaseId=leaseId;
        InquiryLeaseUntil=leaseUntil;
    }

    public void RecordInquiry(Guid leaseId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode=null)
    {
        if(leaseId==Guid.Empty) throw new ArgumentException("Inquiry lease is required.",nameof(leaseId));
        if(InquiryLeaseId!=leaseId || InquiryLeaseUntil is null || InquiryLeaseUntil<=checkedAt)
            throw new InvalidOperationException("Inquiry lease is no longer owned by this worker.");
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        if(Status is not (PaymentAttemptStatus.Initiating or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Expired))
            throw new InvalidOperationException("Only non-terminal payment attempts can be reconciled.");
        if(checkedAt<CreatedAt) throw new ArgumentOutOfRangeException(nameof(checkedAt));
        if(nextInquiryAt is not null && nextInquiryAt<=checkedAt) throw new ArgumentOutOfRangeException(nameof(nextInquiryAt));
        var normalized=outcome.Trim();
        if(normalized.Length>30) throw new ArgumentException("Inquiry outcome is too long.",nameof(outcome));
        if(errorCode is not null && errorCode.Trim().Length>100) throw new ArgumentException("Inquiry error code is too long.",nameof(errorCode));
        LastInquiryAt=checkedAt;
        if(!string.Equals(normalized,"ManualReviewRequired",StringComparison.Ordinal))
            InquiryCount=checked(InquiryCount+1);
        LastInquiryOutcome=normalized;
        LastInquiryErrorCode=errorCode?.Trim();
        if(string.Equals(normalized,"DefinitelyNotPaid",StringComparison.Ordinal))
        {
            var failure=string.IsNullOrWhiteSpace(errorCode) ? "ProviderConfirmedNotPaid" : errorCode.Trim();
            FailureCode=failure[..Math.Min(failure.Length,100)];
            FailedAt=checkedAt;
            Status=PaymentAttemptStatus.Failed;
            NextInquiryAt=null;
            ClearInquiryLease();
            return;
        }
        NextInquiryAt=nextInquiryAt;
        ClearInquiryLease();
    }

    private void ClearInquiryLease()
    {
        InquiryLeaseId=null;
        InquiryLeaseUntil=null;
    }
}
