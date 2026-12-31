using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class RegisterStudentAccountServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private const string PhoneNumber = "+989123456789";

    [Fact]
    public async Task RegisterCreatesPendingAccountAndRequestsOtp()
    {
        var repository = new FakeStudentAccountRepository();
        var otp = new FakeOneTimePasswordService();
        var service = new RegisterStudentAccountService(repository, otp, new FixedTimeProvider(FixedNow));
        var result = await service.RegisterAsync(PhoneNumber, CancellationToken.None);

        var account = Assert.Single(repository.Accounts);
        Assert.Equal(account.Id, result.AccountId);
        Assert.Equal(StudentAccountStatus.PendingVerification, result.Status);
        Assert.Equal(FixedNow, account.CreatedAt);
        Assert.Equal(PhoneNumber, otp.RequestedPhoneNumber);
    }

    [Fact]
    public async Task RegisterResendsOtpForExistingPendingAccount()
    {
        var repository = new FakeStudentAccountRepository();
        var pending = StudentAccount.Create(PhoneNumber, FixedNow);
        repository.Accounts.Add(pending);
        var otp = new FakeOneTimePasswordService();
        var service = new RegisterStudentAccountService(repository, otp, new FixedTimeProvider(FixedNow));

        var result = await service.RegisterAsync(PhoneNumber, CancellationToken.None);

        Assert.Equal(pending.Id, result.AccountId);
        Assert.Equal(StudentAccountStatus.PendingVerification, result.Status);
        Assert.Single(repository.Accounts);
        Assert.Equal(PhoneNumber, otp.RequestedPhoneNumber);
    }

    [Fact]
    public async Task RegisterRejectsActivePhoneWithoutRequestingOtp()
    {
        var repository = new FakeStudentAccountRepository();
        var active = StudentAccount.Create(PhoneNumber, FixedNow);
        active.VerifyPhone();
        repository.Accounts.Add(active);
        var otp = new FakeOneTimePasswordService();
        var service = new RegisterStudentAccountService(repository, otp, new FixedTimeProvider(FixedNow));

        await Assert.ThrowsAsync<DuplicateStudentPhoneException>(
            () => service.RegisterAsync(PhoneNumber, CancellationToken.None));

        Assert.Single(repository.Accounts);
        Assert.Null(otp.RequestedPhoneNumber);
    }

    [Fact]
    public async Task VerifyPhoneActivatesPendingAccountAfterValidOtp()
    {
        var repository = new FakeStudentAccountRepository();
        var account = StudentAccount.Create(PhoneNumber, FixedNow);
        repository.Accounts.Add(account);
        var otp = new FakeOneTimePasswordService { VerifyResult = true };
        var service = new VerifyStudentPhoneService(repository, otp, TimeProvider.System);

        var result = await service.VerifyAsync(PhoneNumber, "123456", CancellationToken.None);

        Assert.True(result);
        Assert.Equal(StudentAccountStatus.Active, account.Status);
        Assert.Equal(1, repository.UpdateCalls);
    }

    [Fact]
    public async Task VerifyPhoneKeepsAccountPendingForInvalidOtp()
    {
        var repository = new FakeStudentAccountRepository();
        var account = StudentAccount.Create(PhoneNumber, FixedNow);
        repository.Accounts.Add(account);
        var service = new VerifyStudentPhoneService(repository, new FakeOneTimePasswordService(), TimeProvider.System);

        var result = await service.VerifyAsync(PhoneNumber, "wrong", CancellationToken.None);

        Assert.False(result);
        Assert.Equal(StudentAccountStatus.PendingVerification, account.Status);
        Assert.Equal(0, repository.UpdateCalls);
    }

    private sealed class FakeStudentAccountRepository : IStudentAccountRepository
    {
        public int UpdateCalls { get; private set; }
        public List<StudentAccount> Accounts { get; } = [];

        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Any(account => account.PhoneNumberE164 == phoneNumberE164));

        public Task AddAsync(StudentAccount account, CancellationToken cancellationToken)
        {
            Accounts.Add(account);
            return Task.CompletedTask;
        }

        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.Id == accountId));

        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.PhoneNumberE164 == phoneNumberE164));

        public Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken)
        {
            UpdateCalls++;
            return Task.CompletedTask;
        }

        public async Task<bool> VerifyPendingAccountAndConsumeOtpAsync(
            string phoneNumberE164,
            DateTimeOffset verifiedAt,
            Func<CancellationToken, Task<bool>> verifyOtp,
            CancellationToken cancellationToken)
        {
            var account = Accounts.SingleOrDefault(x => x.PhoneNumberE164 == phoneNumberE164);
            if (account is null || account.Status != StudentAccountStatus.PendingVerification ||
                !await verifyOtp(cancellationToken))
                return false;

            account.VerifyPhone();
            UpdateCalls++;
            return true;
        }

        public async Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId,
            string expectedCurrentPhoneNumberE164, string newPhoneNumberE164, DateTimeOffset changedAt,
            Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken)
        {
            var account = Accounts.SingleOrDefault(x => x.Id == accountId);
            if (account is null || account.Status != StudentAccountStatus.Active ||
                account.PhoneNumberE164 != expectedCurrentPhoneNumberE164 ||
                Accounts.Any(x => x.Id != accountId && x.PhoneNumberE164 == newPhoneNumberE164) ||
                !await verifyOwnershipCodes(cancellationToken))
                return false;
            account.ChangePhoneNumber(newPhoneNumberE164);
            return true;
        }
    }

    private sealed class FakeOneTimePasswordService : IOneTimePasswordService
    {
        public string? RequestedPhoneNumber { get; private set; }
        public bool VerifyResult { get; init; }

        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
        {
            RequestedPhoneNumber = phoneNumberE164;
            return Task.CompletedTask;
        }

        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) =>
            Task.FromResult(VerifyResult);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
