using EduPlatform.Domain.Commerce;
using Xunit;
namespace EduPlatform.Domain.Tests;
public sealed class PaymentAttemptTests
{
    [Fact] public void InitiatesOnlyWithHttpsAndIsIdempotentForSameSession()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid()," SAMPLE ","key-1",now,now.AddMinutes(15));
        Assert.Equal("sample",attempt.ProviderCode);
        var url=new Uri("https://pay.example.test/session");
        attempt.MarkInitiated("provider-ref",url,now.AddSeconds(1));
        attempt.MarkInitiated("provider-ref",url,now.AddSeconds(2));
        Assert.Equal(PaymentAttemptStatus.Pending,attempt.Status);
        Assert.Throws<InvalidOperationException>(()=>attempt.MarkInitiated("other",new Uri("https://pay.example.test/other"),now));
    }
    [Fact] public void RejectsInsecureRedirectAndExpiresOnlyAfterDeadline()
    {
        var now=DateTimeOffset.UtcNow;
        var attempt=PaymentAttempt.Create(Guid.NewGuid(),"sample","key-2",now,now.AddMinutes(15));
        Assert.Throws<ArgumentException>(()=>attempt.MarkInitiated("ref",new Uri("http://pay.example.test"),now));
        attempt.MarkInitiated("ref",new Uri("https://pay.example.test"),now);
        Assert.Throws<InvalidOperationException>(()=>attempt.Expire(now.AddMinutes(14)));
        attempt.Expire(now.AddMinutes(15));
        Assert.Equal(PaymentAttemptStatus.Expired,attempt.Status);
    }

    [Fact] public void VerifiedPaymentCompletesPendingOrExpiredAttemptOnlyForMatchingReference()
    {
        var now=DateTimeOffset.UtcNow;
        var pending=PaymentAttempt.Create(Guid.NewGuid(),"sample","success-key",now,now.AddMinutes(10));
        pending.MarkInitiated("provider-ref",new Uri("https://pay.example.test/session"),now);
        Assert.Throws<InvalidOperationException>(()=>pending.MarkSucceeded("other-ref",now.AddMinutes(1)));
        pending.MarkSucceeded("provider-ref",now.AddMinutes(1));
        pending.MarkSucceeded("provider-ref",now.AddMinutes(2));
        Assert.Equal(PaymentAttemptStatus.Succeeded,pending.Status);

        var expired=PaymentAttempt.Create(Guid.NewGuid(),"sample","expired-key",now,now.AddMinutes(1));
        expired.MarkInitiated("late-ref",new Uri("https://pay.example.test/late"),now);
        expired.Expire(now.AddMinutes(1));
        expired.MarkSucceeded("late-ref",now.AddMinutes(2));
        Assert.Equal(PaymentAttemptStatus.Succeeded,expired.Status);
    }
}