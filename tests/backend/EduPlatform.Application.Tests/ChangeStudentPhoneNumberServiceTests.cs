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

    [Fact]
    public async Task RequestSendsPurposeBoundCodesToBothNumbersForActiveAccount()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp();
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        var result = await service.RequestAsync(account.Id, NewPhone, CancellationToken.None);

        Assert.True(result);
        Assert.Equal(new[] { CurrentPhone, NewPhone }, otp.RequestedPhones);
        Assert.All(otp.RequestPurposes, purpose => Assert.Equal(ChangeStudentPhoneNumberService.OtpPurpose, purpose));
        Assert.Equal(CurrentPhone, account.PhoneNumberE164);
        Assert.Equal(0, repository.ChangeCalls);
    }

    [Fact]
    public async Task RequestInvalidatesBothPhoneChallengesWhenSecondDeliveryFails()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp { RequestFailureAt = 2 };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RequestAsync(account.Id, NewPhone, CancellationToken.None));

        Assert.Equal(new[] { CurrentPhone, NewPhone }, otp.RequestedPhones);
        Assert.Equal(new[] { CurrentPhone }, otp.InvalidatedPhones);
        Assert.Equal(CurrentPhone, account.PhoneNumberE164);
        Assert.Equal(0, repository.ChangeCalls);
    }

    [Fact]
    public async Task RequestDoesNotInvalidateAnExistingChallengeWhenFirstIssuanceIsThrottled()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp { RequestFailureAt = 1 };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RequestAsync(account.Id, NewPhone, CancellationToken.None));

        Assert.Equal(new[] { CurrentPhone }, otp.RequestedPhones);
        Assert.Empty(otp.InvalidatedPhones);
    }

    [Fact]
    public async Task RequestRejectsPhoneAlreadyOwnedByAnotherAccount()
    {
        var account = ActiveAccount();
        var other = StudentAccount.Create(NewPhone, Now);
        other.VerifyPhone();
        var repository = new FakeAccountRepository(account, other);
        var otp = new PurposeBoundOtp();
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        var result = await service.RequestAsync(account.Id, NewPhone, CancellationToken.None);

        Assert.False(result);
        Assert.Empty(otp.RequestedPhones);
    }

    [Fact]
    public async Task ConfirmChangesPhoneOnlyAfterBothPurposeBoundCodesAreValid()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp { PairVerificationResult = true };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        var result = await service.ConfirmAsync(
            account.Id, NewPhone, CurrentCode, NewCode, CancellationToken.None);

        Assert.True(result);
        Assert.Equal(NewPhone, account.PhoneNumberE164);
        Assert.Equal(1, repository.ChangeCalls);
        Assert.Equal((CurrentPhone, CurrentCode, NewPhone, NewCode, ChangeStudentPhoneNumberService.OtpPurpose), otp.Pair);
        Assert.Equal(Now, repository.ChangedAt);
    }

    [Fact]
    public async Task ConfirmDoesNotChangeAccountWhenEitherOtpIsInvalid()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp { PairVerificationResult = false };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        var result = await service.ConfirmAsync(
            account.Id, NewPhone, CurrentCode, "000000", CancellationToken.None);

        Assert.False(result);
        Assert.Equal(CurrentPhone, account.PhoneNumberE164);
        Assert.Equal(1, repository.ChangeCalls);
    }

    [Fact]
    public async Task LegacyOtpImplementationCannotAuthorizePhoneChange()
    {
        IOneTimePasswordService otp = new LegacyOtp();
        Assert.False(await otp.VerifyCodeAsync(CurrentPhone, CurrentCode, ChangeStudentPhoneNumberService.OtpPurpose, CancellationToken.None));
        Assert.False(await otp.VerifyCodesAsync(CurrentPhone, CurrentCode, NewPhone, NewCode, ChangeStudentPhoneNumberService.OtpPurpose, CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            otp.RequestCodeAsync(CurrentPhone, ChangeStudentPhoneNumberService.OtpPurpose, CancellationToken.None));
    }

    [Fact]
    public async Task ConfirmRejectsNullAndMalformedValuesWithoutThrowingOrConsumingCodes()
    {
        var account = ActiveAccount();
        var repository = new FakeAccountRepository(account);
        var otp = new PurposeBoundOtp { PairVerificationResult = true };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        Assert.False(await service.ConfirmAsync(
            account.Id, null!, CurrentCode, NewCode, CancellationToken.None));
        Assert.False(await service.ConfirmAsync(
            account.Id, NewPhone, null!, NewCode, CancellationToken.None));
        Assert.False(await service.ConfirmAsync(
            account.Id, NewPhone, CurrentCode, null!, CancellationToken.None));
        Assert.False(await service.ConfirmAsync(
            account.Id, NewPhone, "12x456", NewCode, CancellationToken.None));

        Assert.Equal(CurrentPhone, account.PhoneNumberE164);
        Assert.Equal(0, repository.ChangeCalls);
        Assert.Null(otp.Pair);
    }

    [Fact]
    public async Task ConfirmRejectsNewPhoneThatBecameOwnedBeforeConfirmation()
    {
        var account = ActiveAccount();
        var other = StudentAccount.Create(NewPhone, Now);
        other.VerifyPhone();
        var repository = new FakeAccountRepository(account, other);
        var otp = new PurposeBoundOtp { PairVerificationResult = true };
        var service = new ChangeStudentPhoneNumberService(repository, otp, new FixedTimeProvider(Now));

        var result = await service.ConfirmAsync(
            account.Id, NewPhone, CurrentCode, NewCode, CancellationToken.None);

        Assert.False(result);
        Assert.Equal(CurrentPhone, account.PhoneNumberE164);
        Assert.Empty(otp.RequestedPhones);
        Assert.Null(otp.Pair);
        Assert.Equal(0, repository.ChangeCalls);
    }

    private static StudentAccount ActiveAccount()
    {
        var account = StudentAccount.Create(CurrentPhone, Now);
        account.VerifyPhone();
        return account;
    }

    private sealed class FakeAccountRepository(params StudentAccount[] accounts) : IStudentAccountRepository
    {
        public int ChangeCalls { get; private set; }
        public DateTimeOffset? ChangedAt { get; private set; }

        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(accounts.Any(x => x.PhoneNumberE164 == phoneNumberE164));

        public Task AddAsync(StudentAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(accounts.SingleOrDefault(x => x.Id == accountId));
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(accounts.SingleOrDefault(x => x.PhoneNumberE164 == phoneNumberE164));
        public Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
            Guid accountId, string expectedCurrentPhoneNumberE164, string newPhoneNumberE164,
            DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken)
        {
            ChangeCalls++;
            ChangedAt = changedAt;
            var account = accounts.SingleOrDefault(x => x.Id == accountId);
            if (account is null || account.Status != StudentAccountStatus.Active ||
                !string.Equals(account.PhoneNumberE164, expectedCurrentPhoneNumberE164, StringComparison.Ordinal) ||
                accounts.Any(x => x.Id != accountId && x.PhoneNumberE164 == newPhoneNumberE164))
                return Task.FromResult(false);
            return CompleteChangeAsync(account, newPhoneNumberE164, verifyOwnershipCodes, cancellationToken);
        }

        private async Task<bool> CompleteChangeAsync(
            StudentAccount account, string newPhoneNumberE164,
            Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken)
        {
            if (!await verifyOwnershipCodes(cancellationToken)) return false;
            account.ChangePhoneNumber(newPhoneNumberE164);
            return true;
        }
    }

    private sealed class PurposeBoundOtp : IOneTimePasswordService
    {
        public List<string> RequestedPhones { get; } = [];
        public List<string> RequestPurposes { get; } = [];
        public List<string> InvalidatedPhones { get; } = [];
        public int RequestFailureAt { get; init; }
        public bool PairVerificationResult { get; init; }
        public (string FirstPhone, string FirstCode, string SecondPhone, string SecondCode, string Purpose)? Pair { get; private set; }

        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
        {
            RequestedPhones.Add(phoneNumberE164);
            RequestPurposes.Add(purpose);
            if (RequestFailureAt == RequestedPhones.Count)
                throw new InvalidOperationException("Simulated OTP delivery failure.");
            return Task.CompletedTask;
        }

        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, string purpose, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> InvalidateCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
        {
            InvalidatedPhones.Add(phoneNumberE164);
            return Task.FromResult(true);
        }

        public Task<bool> VerifyCodesAsync(
            string firstPhoneNumberE164, string firstCode,
            string secondPhoneNumberE164, string secondCode,
            string purpose, CancellationToken cancellationToken)
        {
            Pair = (firstPhoneNumberE164, firstCode, secondPhoneNumberE164, secondCode, purpose);
            return Task.FromResult(PairVerificationResult);
        }
    }

    private sealed class LegacyOtp : IOneTimePasswordService
    {
        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
