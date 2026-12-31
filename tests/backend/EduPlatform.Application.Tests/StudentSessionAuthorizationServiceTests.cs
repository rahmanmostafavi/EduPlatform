using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class StudentSessionAuthorizationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ActiveStudentAndActiveBoundSessionAreAuthorized()
    {
        var account = CreateActiveStudent();
        var sessions = new FakeSessions { IsActiveResult = true };
        var service = CreateService(account, sessions);

        var result = await service.IsSessionActiveAsync(account.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.True(result);
        Assert.Equal(Now, sessions.LastNow);
        Assert.Equal(TimeSpan.FromDays(30), sessions.LastInactivityLimit);
        Assert.Equal(account.Id, sessions.LastAccountId);
    }

    [Fact]
    public async Task RevokedOrExpiredSessionIsRejected()
    {
        var account = CreateActiveStudent();
        var sessions = new FakeSessions { IsActiveResult = false };
        var service = CreateService(account, sessions);

        var result = await service.IsSessionActiveAsync(account.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.False(result);
        Assert.Equal(1, sessions.CheckCalls);
    }

    [Fact]
    public async Task SuspendedAccountIsRejectedBeforeSessionLookup()
    {
        var account = StudentAccount.Create("+989123456789", Now);
        account.VerifyPhone();
        account.Suspend();
        var sessions = new FakeSessions { IsActiveResult = true };
        var service = CreateService(account, sessions);

        var result = await service.IsSessionActiveAsync(account.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.False(result);
        Assert.Equal(0, sessions.CheckCalls);
    }

    [Fact]
    public async Task UnknownAccountIsRejectedBeforeSessionLookup()
    {
        var sessions = new FakeSessions { IsActiveResult = true };
        var service = new StudentSessionAuthorizationService(
            new MissingAccounts(), sessions, new FixedTimeProvider(Now));

        var result = await service.IsSessionActiveAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.False(result);
        Assert.Equal(0, sessions.CheckCalls);
    }

    [Fact]
    public async Task EmptyAccountOrSessionIdentifierIsRejected()
    {
        var account = CreateActiveStudent();
        var sessions = new FakeSessions { IsActiveResult = true };
        var service = CreateService(account, sessions);

        Assert.False(await service.IsSessionActiveAsync(Guid.Empty, Guid.NewGuid(), CancellationToken.None));
        Assert.False(await service.IsSessionActiveAsync(account.Id, Guid.Empty, CancellationToken.None));
        Assert.Equal(0, sessions.CheckCalls);
    }

    private static StudentAccount CreateActiveStudent()
    {
        var account = StudentAccount.Create("+989123456789", Now);
        account.VerifyPhone();
        return account;
    }

    private static StudentSessionAuthorizationService CreateService(StudentAccount account, FakeSessions sessions) =>
        new(new FakeAccounts(account), sessions, new FixedTimeProvider(Now));

    private sealed class FakeAccounts(StudentAccount account) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(account.PhoneNumberE164 == phoneNumberE164);

        public Task AddAsync(StudentAccount newAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(account.Id == accountId ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(account.PhoneNumberE164 == phoneNumberE164 ? account : null);
        public Task UpdateAsync(StudentAccount updatedAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId,
            string expectedCurrentPhoneNumberE164, string newPhoneNumberE164, DateTimeOffset changedAt,
            Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken)
        {
            if (account.Id != accountId || account.Status != StudentAccountStatus.Active ||
                account.PhoneNumberE164 != expectedCurrentPhoneNumberE164 ||
                account.PhoneNumberE164 == newPhoneNumberE164)
                return Task.FromResult(false);
            account.ChangePhoneNumber(newPhoneNumberE164);
            return Task.FromResult(true);
        }
    }

    private sealed class MissingAccounts : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(StudentAccount newAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult<StudentAccount?>(null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult<StudentAccount?>(null);
        public Task UpdateAsync(StudentAccount updatedAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId,
            string expectedCurrentPhoneNumberE164, string newPhoneNumberE164, DateTimeOffset changedAt,
            Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FakeSessions : IStudentSessionRepository
    {
        public bool IsActiveResult { get; init; }
        public int CheckCalls { get; private set; }
        public Guid LastAccountId { get; private set; }
        public DateTimeOffset LastNow { get; private set; }
        public TimeSpan LastInactivityLimit { get; private set; }

        public Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(Guid studentAccountId, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StudentSession>>([]);

        public Task<int> RevokeAllForAccountAndAuditAsync(Guid studentAccountId, DateTimeOffset revokedAt,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<bool> IsActiveAsync(Guid studentAccountId, Guid sessionId, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            CheckCalls++;
            LastAccountId = studentAccountId;
            LastNow = now;
            LastInactivityLimit = inactivityLimit;
            return Task.FromResult(IsActiveResult);
        }

        public Task<bool> AddWithinDeviceLimitAndAuditAsync(StudentSession session, SecurityAuditEvent auditEvent,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
            StudentSession session, SecurityAuditEvent auditEvent, string expectedPhoneNumberE164,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit,
            Func<CancellationToken, Task<bool>> verifyOtp, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(null);
        public Task<StudentSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(null);
        public Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> UpdateAsync(StudentSession session, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> RotateWithHistoryAndAuditAsync(StudentSession session, ConsumedStudentRefreshToken consumedToken,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<ConsumedStudentRefreshToken?>(null);
        public Task RevokeTokenFamilyAndAuditAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
