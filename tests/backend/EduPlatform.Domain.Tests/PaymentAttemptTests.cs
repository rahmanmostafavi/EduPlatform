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
}