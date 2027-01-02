using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class PaymentAttemptTests
{
    private static PaymentAttempt Create() => PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddMinutes(15));

    [Fact]
    public void CreateStartsInitiating()
    {
        var attempt=Create();
        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
        Assert.Equal(0,attempt.InquiryCount);
        Assert.Equal(attempt.CreatedAt.AddMinutes(1),attempt.NextInquiryAt);
    }

    [Fact]
    public void InitiatingAttemptCanRecordInquiryAfterAmbiguousCheckoutStart()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));

        var leaseId=Guid.NewGuid();
        attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        attempt.RecordInquiry(leaseId,"Unknown",now.AddMinutes(1),now.AddMinutes(6),"Timeout");

        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
        Assert.Equal(1,attempt.InquiryCount);
        Assert.Equal(now.AddMinutes(6),attempt.NextInquiryAt);
    }

    [Fact]
    public void ProviderVerifiedPaidInquiryCanCompleteInitiatingAttemptWithoutStoredReference()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));

        attempt.MarkSucceeded("provider-reference-from-inquiry",now.AddMinutes(2));

        Assert.Equal(PaymentAttemptStatus.Succeeded,attempt.Status);
        Assert.Equal("provider-reference-from-inquiry",attempt.ProviderPaymentReference);
        Assert.Null(attempt.NextInquiryAt);
    }

    [Fact]
    public void DefinitiveNegativeInquiryTransitionsAttemptToFailed()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));

        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        attempt.RecordInquiry(leaseId,"DefinitelyNotPaid",now.AddMinutes(2),now.AddMinutes(7),"DECLINED");

        Assert.Equal(PaymentAttemptStatus.Failed,attempt.Status);
        Assert.Equal("DECLINED",attempt.FailureCode);
        Assert.Equal(now.AddMinutes(2),attempt.FailedAt);
        Assert.Null(attempt.NextInquiryAt);
        Assert.Equal(1,attempt.InquiryCount);
        Assert.Equal("DefinitelyNotPaid",attempt.LastInquiryOutcome);
    }

    [Fact]
    public void MarkInitiatedSchedulesInquiryAtCheckoutExpiry()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        Assert.Equal(PaymentAttemptStatus.Pending,attempt.Status);
        Assert.Equal(attempt.ExpiresAt,attempt.NextInquiryAt);
    }

    [Fact]
    public void ExpiredAttemptCanRecordInquiryAndRetrySchedule()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        attempt.Expire(now.AddMinutes(2));
        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        attempt.RecordInquiry(leaseId,"Pending",now.AddMinutes(2),now.AddMinutes(3),"pending");
        Assert.Equal(1,attempt.InquiryCount);
        Assert.Equal(now.AddMinutes(2),attempt.LastInquiryAt);
        Assert.Equal(now.AddMinutes(3),attempt.NextInquiryAt);
        Assert.Equal("Pending",attempt.LastInquiryOutcome);
    }

    [Fact]
    public void SucceededAttemptCannotBeReconciled()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        attempt.MarkSucceeded("provider-ref",now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(()=>attempt.AssignInquiryLease(Guid.NewGuid(),now.AddMinutes(5)));
    }
    [Fact]
    public void ManualReviewStopsAutomaticRetriesWithoutCountingAsProviderInquiry()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        var firstLease=Guid.NewGuid(); attempt.AssignInquiryLease(firstLease,now.AddMinutes(5));
        attempt.RecordInquiry(firstLease,"Unknown",now.AddMinutes(1),now.AddMinutes(6),"Timeout");
        var reviewLease=Guid.NewGuid(); attempt.AssignInquiryLease(reviewLease,now.AddDays(7).AddMinutes(5));
        attempt.RecordInquiry(reviewLease,"ManualReviewRequired",now.AddDays(7),null,"RetryLimitReached");
        Assert.Equal(1,attempt.InquiryCount);
        Assert.Equal("ManualReviewRequired",attempt.LastInquiryOutcome);
        Assert.Equal("RetryLimitReached",attempt.LastInquiryErrorCode);
        Assert.Null(attempt.NextInquiryAt);
        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
    }

    [Fact]
    public void StaleWorkerCannotRecordInquiryAfterLeaseWasReassigned()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        var firstLease=Guid.NewGuid();
        attempt.AssignInquiryLease(firstLease,now.AddMinutes(5));
        var replacementLease=Guid.NewGuid();
        attempt.AssignInquiryLease(replacementLease,now.AddMinutes(10));
        Assert.Throws<InvalidOperationException>(()=>attempt.RecordInquiry(firstLease,"Unknown",now.AddMinutes(1),now.AddMinutes(6)));
        attempt.RecordInquiry(replacementLease,"Pending",now.AddMinutes(2),now.AddMinutes(3));
        Assert.Null(attempt.InquiryLeaseId);
        Assert.Null(attempt.InquiryLeaseUntil);
    }

    [Fact]
    public void ExpiredLeaseCannotRecordInquiryEvenBeforeAnotherWorkerReclaimsIt()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        var leaseId=Guid.NewGuid();
        attempt.AssignInquiryLease(leaseId,now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(()=>attempt.RecordInquiry(leaseId,"Unknown",now.AddMinutes(2),now.AddMinutes(3)));
    }

    [Fact]
    public void SuccessfulPaymentClearsInquiryLease()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        attempt.MarkSucceeded("provider-reference",now.AddMinutes(1));
        Assert.Null(attempt.InquiryLeaseId);
        Assert.Null(attempt.InquiryLeaseUntil);
    }

    [Fact]
    public void RecordInquiryNormalizesOutcomeAndErrorCode()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        attempt.RecordInquiry(leaseId," Pending ",now.AddMinutes(1),now.AddMinutes(2)," temporary ");
        Assert.Equal("Pending",attempt.LastInquiryOutcome);
        Assert.Equal("temporary",attempt.LastInquiryErrorCode);
    }

    [Fact]
    public void RecordInquiryRejectsTimestampBeforeAttemptCreation()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        Assert.Throws<ArgumentOutOfRangeException>(()=>attempt.RecordInquiry(leaseId,"Pending",now.AddTicks(-1),now.AddMinutes(2)));
    }

    [Fact]
    public void RecordInquiryRequiresRetryLaterThanCheckTime()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        var leaseId=Guid.NewGuid(); attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));
        Assert.Throws<ArgumentOutOfRangeException>(()=>attempt.RecordInquiry(leaseId,"Pending",now.AddMinutes(1),now.AddMinutes(1)));
    }

    [Fact]
    public void StaleWorkerCannotOverwritePaymentConfirmedByCallback()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        var leaseId=Guid.NewGuid();
        attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));

        // A provider callback wins while the worker is still processing an older inquiry.
        attempt.MarkSucceeded("provider-reference",now.AddMinutes(1));

        Assert.Equal(PaymentAttemptStatus.Succeeded,attempt.Status);
        Assert.Null(attempt.InquiryLeaseId);
        Assert.Null(attempt.NextInquiryAt);
        Assert.Throws<InvalidOperationException>(()=>
            attempt.RecordInquiry(leaseId,"Pending",now.AddMinutes(2),now.AddMinutes(3),"stale-worker"));
        Assert.Equal(PaymentAttemptStatus.Succeeded,attempt.Status);
        Assert.Equal("provider-reference",attempt.ProviderPaymentReference);
        Assert.Null(attempt.LastInquiryOutcome);
    }

    [Fact]
    public void CallbackCanCompleteInitiatingAttemptAndInvalidateActiveWorkerLease()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(15));
        var leaseId=Guid.NewGuid();
        attempt.AssignInquiryLease(leaseId,now.AddMinutes(5));

        attempt.MarkSucceeded("provider-reference-from-callback",now.AddMinutes(1));

        Assert.Equal(PaymentAttemptStatus.Succeeded,attempt.Status);
        Assert.Equal("provider-reference-from-callback",attempt.ProviderPaymentReference);
        Assert.Null(attempt.InquiryLeaseId);
        Assert.Null(attempt.InquiryLeaseUntil);
        Assert.Throws<InvalidOperationException>(()=>
            attempt.RecordInquiry(leaseId,"Unknown",now.AddMinutes(2),now.AddMinutes(3),"timeout"));
    }


    [Fact]
    public void ManualReviewAfterTwelveRecordedInquiriesDoesNotIncrementProviderCount()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddDays(8));
        for(var i=0;i<12;i++)
        {
            var leaseId=Guid.NewGuid();
            var checkedAt=now.AddMinutes(i+1);
            attempt.AssignInquiryLease(leaseId,checkedAt.AddMinutes(5));
            attempt.RecordInquiry(leaseId,"Unknown",checkedAt,checkedAt.AddMinutes(1),"Timeout");
        }

        var reviewAt=now.AddMinutes(20);
        var reviewLease=Guid.NewGuid();
        attempt.AssignInquiryLease(reviewLease,reviewAt.AddMinutes(5));
        attempt.RecordInquiry(reviewLease,"ManualReviewRequired",reviewAt,null,"MaximumInquiryCountReached");

        Assert.Equal(12,attempt.InquiryCount);
        Assert.Equal("ManualReviewRequired",attempt.LastInquiryOutcome);
        Assert.Equal("MaximumInquiryCountReached",attempt.LastInquiryErrorCode);
        Assert.Null(attempt.NextInquiryAt);
        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
    }

    [Fact]
    public void ManualReviewAtSevenDayBoundaryDoesNotMarkPaymentAsFailed()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddDays(8));
        var reviewAt=now.AddDays(7);
        var leaseId=Guid.NewGuid();
        attempt.AssignInquiryLease(leaseId,reviewAt.AddMinutes(5));
        attempt.RecordInquiry(leaseId,"ManualReviewRequired",reviewAt,null,"MaximumInquiryAgeReached");

        Assert.Equal(0,attempt.InquiryCount);
        Assert.Equal(PaymentAttemptStatus.Initiating,attempt.Status);
        Assert.Null(attempt.FailureCode);
        Assert.Null(attempt.FailedAt);
        Assert.Null(attempt.NextInquiryAt);
        Assert.Equal("ManualReviewRequired",attempt.LastInquiryOutcome);
    }

}
