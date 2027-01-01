using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class StudentPhoneChangeRequestTests
{
    private static readonly DateTimeOffset RequestedAt =
        new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ExpiresAt = RequestedAt.AddMinutes(15);

    private static StudentPhoneChangeRequest Create() =>
        StudentPhoneChangeRequest.Create(
            Guid.NewGuid(), "+989123456789", "+989123456780",
            Guid.NewGuid(), "Android device", RequestedAt, ExpiresAt);

    [Fact]
    public void CreateBindsAccountPhonesSessionAndExpiryWithoutChangingAccountPhone()
    {
        var accountId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var request = StudentPhoneChangeRequest.Create(
            accountId, "+989123456789", "+989123456780",
            sessionId, "Android device", RequestedAt, ExpiresAt);

        Assert.NotEqual(Guid.Empty, request.Id);
        Assert.Equal(accountId, request.StudentAccountId);
        Assert.Equal(sessionId, request.InitiatingSessionId);
        Assert.Equal("+989123456789", request.CurrentPhoneNumberE164);
        Assert.Equal("+989123456780", request.NewPhoneNumberE164);
        Assert.Equal(StudentPhoneChangeRequestStatus.Pending, request.Status);
        Assert.True(request.IsPendingAt(RequestedAt));
        Assert.False(request.IsPendingAt(ExpiresAt));
        Assert.Null(request.ResolvedAt);
    }

    [Theory]
    [InlineData("", "+989123456780")]
    [InlineData("+989123456789", "09123456780")]
    [InlineData("+989123456789", "+989123456789")]
    [InlineData("+989123456789", "+98912345678A")]
    public void CreateRejectsInvalidOrIdenticalPhoneNumbers(string current, string proposed)
    {
        Assert.Throws<ArgumentException>(() => StudentPhoneChangeRequest.Create(
            Guid.NewGuid(), current, proposed, Guid.NewGuid(), null, RequestedAt, ExpiresAt));
    }

    [Fact]
    public void CreateRejectsMissingAccountOrSessionAndInvalidExpiry()
    {
        Assert.Throws<ArgumentException>(() => StudentPhoneChangeRequest.Create(
            Guid.Empty, "+989123456789", "+989123456780", Guid.NewGuid(), null, RequestedAt, ExpiresAt));
        Assert.Throws<ArgumentException>(() => StudentPhoneChangeRequest.Create(
            Guid.NewGuid(), "+989123456789", "+989123456780", Guid.Empty, null, RequestedAt, ExpiresAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => StudentPhoneChangeRequest.Create(
            Guid.NewGuid(), "+989123456789", "+989123456780", Guid.NewGuid(), null, RequestedAt, RequestedAt));
    }

    [Fact]
    public void RejectResolvesPendingRequest()
    {
        var request = Create();
        var rejectedAt = RequestedAt.AddMinutes(2);

        request.Reject(rejectedAt);

        Assert.Equal(StudentPhoneChangeRequestStatus.Rejected, request.Status);
        Assert.Equal(rejectedAt, request.ResolvedAt);
        Assert.False(request.IsPendingAt(rejectedAt));
    }

    [Fact]
    public void CancelResolvesPendingRequest()
    {
        var request = Create();
        var cancelledAt = RequestedAt.AddMinutes(2);

        request.Cancel(cancelledAt);

        Assert.Equal(StudentPhoneChangeRequestStatus.Cancelled, request.Status);
        Assert.Equal(cancelledAt, request.ResolvedAt);
    }

    [Fact]
    public void ExpireRequiresExpiryBoundaryToBeReached()
    {
        var request = Create();

        Assert.Throws<InvalidOperationException>(() => request.Expire(ExpiresAt.AddTicks(-1)));

        request.Expire(ExpiresAt);

        Assert.Equal(StudentPhoneChangeRequestStatus.Expired, request.Status);
        Assert.Equal(ExpiresAt, request.ResolvedAt);
    }

    [Fact]
    public void CompleteIsAllowedOnlyBeforeExpiry()
    {
        var request = Create();
        var completedAt = ExpiresAt.AddTicks(-1);

        request.Complete(completedAt);

        Assert.Equal(StudentPhoneChangeRequestStatus.Completed, request.Status);
        Assert.Equal(completedAt, request.ResolvedAt);

        var expired = Create();
        Assert.Throws<InvalidOperationException>(() => expired.Complete(ExpiresAt));
    }

    [Fact]
    public void ResolvedRequestCannotBeResolvedAgain()
    {
        var request = Create();
        request.Reject(RequestedAt.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => request.Cancel(RequestedAt.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => request.Complete(RequestedAt.AddMinutes(2)));
    }
}
