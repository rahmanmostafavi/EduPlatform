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
    public async Task RegisterRejectsDuplicatePhoneWithoutRequestingOtp()
    {
        var repository = new FakeStudentAccountRepository { PhoneAlreadyExists = true };
        var otp = new FakeOneTimePasswordService();
        var service = new RegisterStudentAccountService(repository, otp, new FixedTimeProvider(FixedNow));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RegisterAsync(PhoneNumber, CancellationToken.None));

        Assert.Empty(repository.Accounts);
        Assert.Null(otp.RequestedPhoneNumber);
    }

    private sealed class FakeStudentAccountRepository : IStudentAccountRepository
    {
        public bool PhoneAlreadyExists { get; init; }
        public List<StudentAccount> Accounts { get; } = [];

        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(PhoneAlreadyExists || Accounts.Any(account => account.PhoneNumberE164 == phoneNumberE164));

        public Task AddAsync(StudentAccount account, CancellationToken cancellationToken)
        {
            Accounts.Add(account);
            return Task.CompletedTask;
        }

        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.Id == accountId));
    }

    private sealed class FakeOneTimePasswordService : IOneTimePasswordService
    {
        public string? RequestedPhoneNumber { get; private set; }

        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
        {
            RequestedPhoneNumber = phoneNumberE164;
            return Task.CompletedTask;
        }

        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
