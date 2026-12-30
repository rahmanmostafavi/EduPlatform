using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class OtpChallengeTests
{
    private static readonly DateTimeOffset CreatedAt =
        new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PendingChallengeCannotBeConsumedBeforeDeliveryActivation()
    {
        var challenge = CreateChallenge();

        Assert.Equal(OtpChallengeStatus.PendingDelivery, challenge.Status);
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(CreatedAt));
        challenge.ActivateAfterSuccessfulDelivery(CreatedAt.AddSeconds(1));
        challenge.Consume(CreatedAt.AddSeconds(2));

        Assert.Equal(OtpChallengeStatus.Consumed, challenge.Status);
        Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
    }

    [Fact]
    public void FiveFailedAttemptsLockChallengeAndEraseDigest()
    {
        var challenge = CreateChallenge();
        challenge.ActivateAfterSuccessfulDelivery(CreatedAt.AddSeconds(1));

        for (var attempt = 0; attempt < OtpChallenge.MaximumAttempts; attempt++)
            challenge.RegisterFailedAttempt();

        Assert.Equal(OtpChallengeStatus.Locked, challenge.Status);
        Assert.Equal(OtpChallenge.MaximumAttempts, challenge.Attempts);
        Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
        Assert.Throws<InvalidOperationException>(() => challenge.RegisterFailedAttempt());
    }

    [Fact]
    public void DeliveryFailureMakesChallengePermanentlyUnusable()
    {
        var challenge = CreateChallenge();
        challenge.MarkDeliveryFailed();

        Assert.Equal(OtpChallengeStatus.Failed, challenge.Status);
        Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
        Assert.Throws<InvalidOperationException>(() => challenge.ActivateAfterSuccessfulDelivery(CreatedAt));
    }

    [Fact]
    public void InvalidationMakesPendingAndActiveChallengesUnusable()
    {
        var pending = CreateChallenge();
        pending.Invalidate();
        Assert.Equal(OtpChallengeStatus.Failed, pending.Status);

        var active = CreateChallenge();
        active.ActivateAfterSuccessfulDelivery(CreatedAt.AddSeconds(1));
        active.Invalidate();
        Assert.Equal(OtpChallengeStatus.Failed, active.Status);
        Assert.All(active.CodeHash, value => Assert.Equal(0, value));
    }

    [Fact]
    public void ExpiredActiveChallengeCannotBeConsumedOrReactivated()
    {
        var challenge = CreateChallenge();
        challenge.ActivateAfterSuccessfulDelivery(CreatedAt.AddSeconds(1));
        challenge.Expire(CreatedAt.AddMinutes(4));

        Assert.Equal(OtpChallengeStatus.Failed, challenge.Status);
        Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(CreatedAt.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() => challenge.ActivateAfterSuccessfulDelivery(CreatedAt.AddMinutes(4)));
    }

    [Fact]
    public void FactoryRejectsInvalidDigestAndPurpose()
    {
        Assert.Throws<ArgumentException>(() => OtpChallenge.CreatePendingDelivery(
            "+989123456789", "phone change", new byte[32], CreatedAt,
            CreatedAt.AddMinutes(3), CreatedAt.AddMinutes(1)));
        Assert.Throws<ArgumentException>(() => OtpChallenge.CreatePendingDelivery(
            "+989123456789", "signup", new byte[31], CreatedAt,
            CreatedAt.AddMinutes(3), CreatedAt.AddMinutes(1)));
    }

    private static OtpChallenge CreateChallenge() =>
        OtpChallenge.CreatePendingDelivery(
            "+989123456789", "student.signup", Enumerable.Repeat((byte)0xA5, 32).ToArray(),
            CreatedAt, CreatedAt.AddMinutes(3), CreatedAt.AddMinutes(1));
}
