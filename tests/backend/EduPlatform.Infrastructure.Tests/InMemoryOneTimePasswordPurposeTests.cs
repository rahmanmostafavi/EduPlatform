using EduPlatform.Application.Identity;
using EduPlatform.Infrastructure.Identity;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class InMemoryOneTimePasswordPurposeTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private const string Phone = "+989123456789";

    [Fact]
    public async Task CodeCannotBeUsedForDifferentPurposeAndMismatchDoesNotConsumeIt()
    {
        var delivery = new CapturingDelivery();
        var service = new InMemoryOneTimePasswordService(delivery, new FixedTimeProvider(FixedNow));
        await service.RequestCodeAsync(Phone, "student-phone-change", CancellationToken.None);
        var issuedCode = delivery.LastCode!;

        Assert.False(await service.VerifyCodeAsync(Phone, issuedCode, "student.sign-in", CancellationToken.None));
        Assert.True(await service.VerifyCodeAsync(Phone, issuedCode, "student-phone-change", CancellationToken.None));
        Assert.False(await service.VerifyCodeAsync(Phone, issuedCode, "student-phone-change", CancellationToken.None));
    }

    [Fact]
    public async Task DifferentPurposesHaveIndependentCooldownsAndEntries()
    {
        var delivery = new CapturingDelivery();
        var service = new InMemoryOneTimePasswordService(delivery, new FixedTimeProvider(FixedNow));
        await service.RequestCodeAsync(Phone, "default", CancellationToken.None);
        var defaultCode = delivery.LastCode;
        await service.RequestCodeAsync(Phone, "student-phone-change", CancellationToken.None);
        var changeCode = delivery.LastCode;

        Assert.NotEqual(defaultCode, changeCode);
        Assert.True(await service.VerifyCodeAsync(Phone, defaultCode!, "default", CancellationToken.None));
        Assert.True(await service.VerifyCodeAsync(Phone, changeCode!, "student-phone-change", CancellationToken.None));
    }

    private sealed class CapturingDelivery : IOneTimePasswordDelivery
    {
        public string? LastCode { get; private set; }
        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
