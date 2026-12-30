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
        Assert.Null(attempt.NextInquiryAt);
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
        attempt.RecordInquiry("Pending",now.AddMinutes(2),now.AddMinutes(3),"pending");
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
        Assert.Throws<InvalidOperationException>(()=>attempt.RecordInquiry("Paid",now.AddSeconds(2),null));
    }
    [Fact]
    public void RecordInquiryNormalizesOutcomeAndErrorCode()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        attempt.RecordInquiry(" Pending ",now.AddMinutes(1),now.AddMinutes(2)," temporary ");
        Assert.Equal("Pending",attempt.LastInquiryOutcome);
        Assert.Equal("temporary",attempt.LastInquiryErrorCode);
    }

    [Fact]
    public void RecordInquiryRejectsTimestampBeforeAttemptCreation()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        Assert.Throws<ArgumentOutOfRangeException>(()=>attempt.RecordInquiry("Pending",now.AddTicks(-1),now.AddMinutes(2)));
    }

    [Fact]
    public void RecordInquiryRequiresRetryLaterThanCheckTime()
    {
        var now=DateTimeOffset.UtcNow; var attempt=PaymentAttempt.Create(Guid.NewGuid(),"test","key-1",now,now.AddMinutes(1));
        attempt.MarkInitiated("provider-ref",new Uri("https://gateway.example/checkout"),now);
        Assert.Throws<ArgumentOutOfRangeException>(()=>attempt.RecordInquiry("Pending",now.AddMinutes(1),now.AddMinutes(1)));
    }

}
