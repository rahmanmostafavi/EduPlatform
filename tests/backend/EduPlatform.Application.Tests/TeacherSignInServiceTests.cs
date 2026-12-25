using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class TeacherSignInServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SignInRejectsInvalidOtpFormatWithoutCallingOtpVerifier()
    {
        var account = CreateActiveAccount();
        var otp = new FakeOtp();
        var accounts = new FakeAccounts(account);
        var service = CreateService(accounts, otp);

        var result = await service.SignInAsync(account.PhoneNumberE164, "123", null, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, otp.VerifyCalls);
        Assert.Equal(0, accounts.SaveCount);
    }

    [Fact]
    public async Task PendingProvisionedTeacherCanRequestCodeAndBeActivatedAfterSuccessfulVerification()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        var otp = new FakeOtp();
        var accounts = new FakeAccounts(account);
        var service = CreateService(accounts, otp);

        await service.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);
        var result = await service.SignInAsync(account.PhoneNumberE164, "123456", "Windows", CancellationToken.None);

        Assert.Equal(1, otp.RequestCalls);
        Assert.Equal(1, otp.VerifyCalls);
        Assert.NotNull(result);
        Assert.Equal(TeacherAccountStatus.Active, account.Status);
        Assert.Equal(1, accounts.SaveCount);
    }

    [Fact]
    public async Task SuspendedTeacherCannotRequestCodeOrSignIn()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.Suspend();
        var otp = new FakeOtp();
        var accounts = new FakeAccounts(account);
        var service = CreateService(accounts, otp);

        await service.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);
        var result = await service.SignInAsync(account.PhoneNumberE164, "123456", null, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, otp.RequestCalls);
        Assert.Equal(0, otp.VerifyCalls);
        Assert.Equal(0, accounts.SaveCount);
    }

    private static TeacherAccount CreateActiveAccount()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.VerifyPhone();
        return account;
    }

    private static TeacherSignInService CreateService(FakeAccounts accounts, FakeOtp otp) =>
        new(accounts, otp,
            new TeacherSessionService(accounts, new FakeSessions(), new FakeAudit(), new FixedTimeProvider(Now)));

    private sealed class FakeOtp : ITeacherOneTimePasswordService
    {
        public int RequestCalls { get; private set; }
        public int VerifyCalls { get; private set; }

        public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
        {
            RequestCalls++;
            return Task.CompletedTask;
        }

        public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            VerifyCalls++;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeAccounts(TeacherAccount account) : ITeacherAccountRepository
    {
        public int SaveCount { get; private set; }
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(TeacherAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherAccount?>(account.Id == teacherProfileId ? account : null);
        public Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherAccount?>(account.PhoneNumberE164 == phoneNumberE164 ? account : null);
        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSessions : ITeacherSessionRepository
    {
        public Task<bool> AddWithinDeviceLimitAsync(TeacherSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<TeacherSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) => Task.FromResult<TeacherSession?>(null);
        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> RotateWithHistoryAsync(TeacherSession session, ConsumedTeacherRefreshToken consumedToken, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<ConsumedTeacherRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) => Task.FromResult<ConsumedTeacherRefreshToken?>(null);
        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeAudit : ISecurityAuditRepository
    {
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
