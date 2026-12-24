using EduPlatform.Application.Identity;
using EduPlatform.Infrastructure.Identity;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class InMemoryOneTimePasswordServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private const string PhoneNumber = "+989123456789";

    [Fact]
    public async Task ValidCodeCanBeVerifiedOnlyOnce()
    {
        var delivery = new FakeDelivery();
        var service = new InMemoryOneTimePasswordService(delivery, new MutableTimeProvider(FixedNow));
        await service.RequestCodeAsync(PhoneNumber, CancellationToken.None);

        Assert.Matches("^\\d{6}$", delivery.LastCode);
        Assert.True(await service.VerifyCodeAsync(PhoneNumber, delivery.LastCode!, CancellationToken.None));
        Assert.False(await service.VerifyCodeAsync(PhoneNumber, delivery.LastCode!, CancellationToken.None));
    }

    [Fact]
    public async Task CodeExpiresAfterThreeMinutes()
    {
        var delivery = new FakeDelivery();
        var clock = new MutableTimeProvider(FixedNow);
        var service = new InMemoryOneTimePasswordService(delivery, clock);
        await service.RequestCodeAsync(PhoneNumber, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(3));

        Assert.False(await service.VerifyCodeAsync(PhoneNumber, delivery.LastCode!, CancellationToken.None));
    }

    [Fact]
    public async Task FiveWrongAttemptsInvalidateCode()
    {
        var delivery = new FakeDelivery();
        var service = new InMemoryOneTimePasswordService(delivery, new MutableTimeProvider(FixedNow));
        await service.RequestCodeAsync(PhoneNumber, CancellationToken.None);
        var incorrectCode = delivery.LastCode == "000000" ? "000001" : "000000";

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.False(await service.VerifyCodeAsync(PhoneNumber, incorrectCode, CancellationToken.None));
        }

        Assert.False(await service.VerifyCodeAsync(PhoneNumber, delivery.LastCode!, CancellationToken.None));
    }

    [Fact]
    public async Task RequestCooldownRejectsImmediateResend()
    {
        var delivery = new FakeDelivery();
        var service = new InMemoryOneTimePasswordService(delivery, new MutableTimeProvider(FixedNow));
        await service.RequestCodeAsync(PhoneNumber, CancellationToken.None);

        await Assert.ThrowsAsync<OtpRequestThrottledException>(
            () => service.RequestCodeAsync(PhoneNumber, CancellationToken.None));
    }

    private sealed class FakeDelivery : IOneTimePasswordDelivery
    {
        public string? LastCode { get; private set; }
        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }
}
