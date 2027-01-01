using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class ChangeStudentPhoneNumberServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private const string CurrentPhone = "+989123456789";
    private const string NewPhone = "+989123456780";
    private const string CurrentCode = "123456";
    private const string NewCode = "654321";
    private static readonly Guid SessionId = Guid.NewGuid();

    [Fact]
    public async Task RequestPersistsRequestAndUsesUniquePurposeForBothPhones()
    {
        var account = ActiveAccount();
        var requests = new FakeRequestRepository();
        var otp = new FakeOtp();
        var service = CreateService(account, requests, otp);

        var requestId = await service.RequestAsync(
            account.Id, SessionId, "Android device", NewPhone, CancellationToken.None);

        Assert.NotNull(requestId);
        Assert.Equal(requestId, requests.Request?.Id);
        Assert.Equal(new[] { CurrentPhone, NewPhone }, otp.RequestedPhones);
        Assert.Equal(2, otp.Purposes.Count);
        Assert.All(otp.Purposes, purpose =>
            Assert.Equal(ChangeStudentPhoneNumberService.GetOtpPurpose(requestId!.Value), purpose));
        Assert.Equal(CurrentPhone, requests.Request!.CurrentPhoneNumberE164);
        Assert.Equal(SessionId, requests.Request.InitiatingSessionId);
    }

    [Fact]
    public async Task RequestFailureInvalidatesOnlyItsOwnPairAndCancelsRequest()
    {
        var account = ActiveAccount();
        var requests = new FakeRequestRepository();
        var otp = new FakeOtp { FailAt = 2 };
        var service = CreateService(account, requests, otp);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RequestAsync(
            account.Id, SessionId, null, NewPhone, CancellationToken.None));

        Assert.NotNull(requests.Request);
        Assert.Equal(StudentPhoneChangeRequestStatus.Cancelled, requests.Request!.Status);
        Assert.Equal(new[] { CurrentPhone, NewPhone }, otp.InvalidatedPhones);
        Assert.Single(otp.Purposes.Distinct());
    }

    [Fact]
    public async Task ConfirmUsesPhonesAndPurposeFromPersistedRequest()
    {
        var account = ActiveAccount();
        var requests = new FakeRequestRepository();
        var otp = new FakeOtp { PairResult = true };
        var service = CreateService(account, requests, otp);
        var requestId = await service.RequestAsync(
            account.Id, SessionId, null, NewPhone, CancellationToken.None);

        var changed = await service.ConfirmAsync(
            account.Id, requestId!.Value, CurrentCode, NewCode, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal((CurrentPhone, CurrentCode, NewPhone, NewCode,
            ChangeStudentPhoneNumberService.GetOtpPurpose(requestId.Value)), otp.Pair);
        Assert.Equal(StudentPhoneChangeRequestStatus.Completed, requests.Request!.Status);
    }

    [Fact]
    public async Task ConfirmRejectsMalformedCodesWithoutCallingOtpService()
    {
        var account = ActiveAccount();
        var requests = new FakeRequestRepository();
        var otp = new FakeOtp();
        var service = CreateService(account, requests, otp);
        var requestId = await service.RequestAsync(
            account.Id, SessionId, null, NewPhone, CancellationToken.None);

        var changed = await service.ConfirmAsync(
            account.Id, requestId!.Value, "12x456", NewCode, CancellationToken.None);

        Assert.False(changed);
        Assert.Null(otp.Pair);
        Assert.Equal(StudentPhoneChangeRequestStatus.Pending, requests.Request!.Status);
    }

    [Fact]
    public void PurposeIsUniqueAndRejectsEmptyRequestId()
    {
        var first = ChangeStudentPhoneNumberService.GetOtpPurpose(Guid.NewGuid());
        var second = ChangeStudentPhoneNumberService.GetOtpPurpose(Guid.NewGuid());
        Assert.NotEqual(first, second);
        Assert.True(first.Length <= OtpChallenge.MaximumPurposeLength);
        Assert.Throws<ArgumentException>(() => ChangeStudentPhoneNumberService.GetOtpPurpose(Guid.Empty));
    }

    private static ChangeStudentPhoneNumberService CreateService(
        StudentAccount account, FakeRequestRepository requests, FakeOtp otp) =>
        new(new FakeAccountRepository(account), requests, otp, new FixedTimeProvider(Now));

    private static StudentAccount ActiveAccount()
    {
        var account = StudentAccount.Create(CurrentPhone, Now);
        account.VerifyPhone();
        return account;
    }

    private sealed class FakeAccountRepository(StudentAccount account) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task AddAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(account.Id == accountId ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(null);
        public Task UpdateAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
            Guid accountId, string expectedCurrentPhoneNumberE164, string newPhoneNumberE164,
            DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeRequestRepository : IStudentPhoneChangeRequestRepository
    {
        public StudentPhoneChangeRequest? Request { get; private set; }

        public Task<bool> CreatePendingAsync(
            StudentPhoneChangeRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(true);
        }

        public Task<StudentPhoneChangeRequest?> GetPendingAsync(
            Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Request is { } value && value.StudentAccountId == accountId &&
                value.Id == requestId && value.IsPendingAt(now) ? value : null);

        public Task<StudentPhoneChangeRequest?> GetLatestPendingAsync(
            Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Request is { } value && value.StudentAccountId == accountId &&
                value.IsPendingAt(now) ? value : null);

        public Task<bool> CancelPendingAsync(
            Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (Request is not { } value || value.StudentAccountId != accountId ||
                value.Id != requestId || !value.IsPendingAt(now))
                return Task.FromResult(false);
            value.Cancel(now);
            return Task.FromResult(true);
        }

        public async Task<bool> CompleteAsync(
            Guid accountId, Guid requestId, DateTimeOffset changedAt,
            Func<StudentPhoneChangeRequest, CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken)
        {
            if (Request is not { } value || value.StudentAccountId != accountId ||
                value.Id != requestId || !value.IsPendingAt(changedAt))
                return false;
            if (!await verifyOwnershipCodes(value, cancellationToken))
                return false;
            value.Complete(changedAt);
            return true;
        }
    }

    private sealed class FakeOtp : IOneTimePasswordService
    {
        public List<string> RequestedPhones { get; } = [];
        public List<string> Purposes { get; } = [];
        public List<string> InvalidatedPhones { get; } = [];
        public int FailAt { get; init; }
        public bool PairResult { get; init; }
        public (string, string, string, string, string)? Pair { get; private set; }

        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
        {
            RequestedPhones.Add(phoneNumberE164);
            Purposes.Add(purpose);
            if (RequestedPhones.Count == FailAt)
                throw new InvalidOperationException("Simulated delivery failure.");
            return Task.CompletedTask;
        }
        public Task<bool> InvalidateCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
        {
            InvalidatedPhones.Add(phoneNumberE164);
            return Task.FromResult(true);
        }
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, string purpose, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> VerifyCodesAsync(
            string firstPhoneNumberE164, string firstCode, string secondPhoneNumberE164,
            string secondCode, string purpose, CancellationToken cancellationToken)
        {
            Pair = (firstPhoneNumberE164, firstCode, secondPhoneNumberE164, secondCode, purpose);
            return Task.FromResult(PairResult);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
