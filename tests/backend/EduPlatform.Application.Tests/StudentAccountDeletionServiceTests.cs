using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class StudentAccountDeletionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private const string Phone = "+989123456789";

    [Fact]
    public async Task RequestIssuesPurposeBoundCodeForActiveAccount()
    {
        var account = ActiveAccount();
        var otp = new FakeOtp();
        var service = Create(account, otp, new FakeDeletionRepository(), out _);

        Assert.True(await service.RequestCodeAsync(account.Id, CancellationToken.None));
        Assert.Equal((Phone, StudentAccountDeletionService.OtpPurpose), otp.Requested);
    }

    [Fact]
    public async Task RequestDoesNotIssueCodeForDeletedAccount()
    {
        var account = ActiveAccount();
        account.MarkDeleted(Now);
        var otp = new FakeOtp();
        var service = Create(account, otp, new FakeDeletionRepository(), out _);

        Assert.False(await service.RequestCodeAsync(account.Id, CancellationToken.None));
        Assert.Null(otp.Requested);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("12345x")]
    [InlineData("1234567")]
    public async Task ConfirmRejectsMalformedCodeBeforePersistence(string code)
    {
        var account = ActiveAccount();
        var repository = new FakeDeletionRepository();
        var service = Create(account, new FakeOtp(), repository, out _);

        Assert.False(await service.ConfirmAsync(account.Id, code, CancellationToken.None));
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task ConfirmUsesDedicatedPurposeAndExpectedCurrentPhone()
    {
        var account = ActiveAccount();
        var otp = new FakeOtp { VerificationResult = true };
        var repository = new FakeDeletionRepository { Result = true };
        var service = Create(account, otp, repository, out _);

        Assert.True(await service.ConfirmAsync(account.Id, "123456", CancellationToken.None));
        Assert.Equal((Phone, "123456", StudentAccountDeletionService.OtpPurpose), otp.Verification);
        Assert.Equal(Phone, repository.ExpectedPhone);
        Assert.Equal(Now, repository.DeletedAt);
    }

    [Fact]
    public async Task InvalidOtpDoesNotAuthorizeDeletion()
    {
        var account = ActiveAccount();
        var otp = new FakeOtp { VerificationResult = false };
        var repository = new FakeDeletionRepository { Result = false };
        var service = Create(account, otp, repository, out _);

        Assert.False(await service.ConfirmAsync(account.Id, "123456", CancellationToken.None));
        Assert.Equal((Phone, "123456", StudentAccountDeletionService.OtpPurpose), otp.Verification);
    }

    private static StudentAccount ActiveAccount()
    {
        var account = StudentAccount.Create(Phone, Now.AddDays(-1));
        account.VerifyPhone();
        return account;
    }

    private static StudentAccountDeletionService Create(StudentAccount account, FakeOtp otp,
        FakeDeletionRepository repository, out FakeAccountRepository accounts)
    {
        accounts = new FakeAccountRepository(account);
        return new StudentAccountDeletionService(accounts, repository, otp, new FixedTimeProvider(Now));
    }

    private sealed class FakeAccountRepository(StudentAccount account) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(account.PhoneNumberE164 == phoneNumberE164);
        public Task AddAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult<StudentAccount?>(account.Id == accountId ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult<StudentAccount?>(account.PhoneNumberE164 == phoneNumberE164 ? account : null);
        public Task UpdateAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId, string expectedCurrentPhoneNumberE164, string newPhoneNumberE164, DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeDeletionRepository : IStudentAccountDeletionRepository
    {
        public int Calls { get; private set; }
        public bool Result { get; init; }
        public DateTimeOffset? DeletedAt { get; private set; }
        public string? ExpectedPhone { get; private set; }
        public async Task<bool> ConfirmDeletionAsync(Guid accountId, string expectedPhoneNumberE164,
            DateTimeOffset deletedAt, Func<CancellationToken, Task<bool>> verifyDeletionCode, CancellationToken cancellationToken)
        {
            Calls++;
            ExpectedPhone = expectedPhoneNumberE164;
            DeletedAt = deletedAt;
            return await verifyDeletionCode(cancellationToken) && Result;
        }
    }

    private sealed class FakeOtp : IOneTimePasswordService
    {
        public (string Phone, string Purpose)? Requested { get; private set; }
        public (string Phone, string Code, string Purpose)? Verification { get; private set; }
        public bool VerificationResult { get; init; }
        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken)
        {
            Requested = (phoneNumberE164, purpose);
            return Task.CompletedTask;
        }
        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, string purpose, CancellationToken cancellationToken)
        {
            Verification = (phoneNumberE164, code, purpose);
            return Task.FromResult(VerificationResult);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
