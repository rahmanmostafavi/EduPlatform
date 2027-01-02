using EduPlatform.Application.Identity;
using System.Security.Cryptography;
using System.Text;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class StudentSignInServiceTests
{
    [Fact]
    public async Task SignInCreatesSessionOnlyForActiveAccountWithValidOtp()
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow);
        account.VerifyPhone();
        var accounts = new FakeAccountRepository(account);
        var otp = new FakeOtpService { VerificationResult = true };
        var sessions = new FakeSessionRepository();
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
        var audit = new FakeAuditRepository();
        var sessionService = new StudentSessionService(accounts, sessions, audit, new FakeRefreshTokenRecoveryProtector(), clock);
        var signIn = new StudentSignInService(accounts, otp, sessionService);

        var result = await signIn.SignInAsync(account.PhoneNumberE164, "123456", "Android", CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.SessionId);
        Assert.NotEmpty(result.RefreshToken);
        Assert.Equal(clock.GetUtcNow().AddDays(30), result.ExpiresAt);
        Assert.Single(sessions.AddedSessions);
        Assert.Equal("session.created", Assert.Single(sessions.AtomicCreateAuditEvents).EventType);
        Assert.Empty(audit.Events);
        Assert.Equal(1, otp.VerifyCalls);
    }

    [Fact]
    public async Task SignInDoesNotConsumeOtpWhenTwoActiveDevicesAlreadyExist()
    {
        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
        account.VerifyPhone();
        var accounts = new FakeAccountRepository(account);
        var otp = new FakeOtpService { VerificationResult = true };
        var sessions = new FakeSessionRepository();
        sessions.AddedSessions.AddRange([
            StudentSession.Create(account.Id, new string('a', 64), now.AddHours(-2), now.AddDays(30), "Device-1"),
            StudentSession.Create(account.Id, new string('b', 64), now.AddHours(-1), now.AddDays(30), "Device-2")
        ]);
        var signIn = new StudentSignInService(accounts, otp,
            new StudentSessionService(accounts, sessions, new FakeAuditRepository(),
                new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now)));

        var result = await signIn.SignInAsync(account.PhoneNumberE164, "123456", "Device-3", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, otp.VerifyCalls);
        Assert.Equal(2, sessions.AddedSessions.Count);
    }

    [Fact]
    public async Task InvalidOtpDoesNotCreateStudentSession()
    {
        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
        account.VerifyPhone();
        var accounts = new FakeAccountRepository(account);
        var otp = new FakeOtpService { VerificationResult = false };
        var sessions = new FakeSessionRepository();
        var signIn = new StudentSignInService(accounts, otp,
            new StudentSessionService(accounts, sessions, new FakeAuditRepository(),
                new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now)));

        var result = await signIn.SignInAsync(account.PhoneNumberE164, "123456", "Android", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(1, otp.VerifyCalls);
        Assert.Empty(sessions.AddedSessions);
        Assert.Empty(sessions.AtomicCreateAuditEvents);
    }

    [Fact]
    public async Task RotateReturnsNullWhenConcurrentPersistenceUpdateLosesRace()
    {
        const string oldRefreshToken = "old-refresh-token-for-concurrency-test";
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow);
        account.VerifyPhone();
        var accounts = new FakeAccountRepository(account);
        var sessions = new FakeSessionRepository { UpdateResult = false };
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(oldRefreshToken)));
        sessions.AddedSessions.Add(StudentSession.Create(account.Id, tokenHash, now, now.AddDays(30)));
        var service = new StudentSessionService(accounts, sessions, new FakeAuditRepository(), new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now));

        var result = await service.RotateAsync(oldRefreshToken, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(1, sessions.RotateWithHistoryCalls);
        Assert.All(sessions.AddedSessions, session => Assert.Null(session.RevokedAt));
    }

    [Fact]
    public async Task RotatePersistsConsumedTokenHash()
    {
        const string oldToken = "refresh-token-history-test";
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow);
        account.VerifyPhone();
        var sessions = new FakeSessionRepository();
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(oldToken)));
        sessions.AddedSessions.Add(StudentSession.Create(account.Id, hash, now, now.AddDays(30)));
        var audit = new FakeAuditRepository();
        var service = new StudentSessionService(new FakeAccountRepository(account), sessions, audit, new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now));

        var result = await service.RotateAsync(oldToken, Guid.NewGuid(), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Single(sessions.ConsumedTokens);
        Assert.Equal(hash, sessions.ConsumedTokens[0].TokenHash);
        Assert.Equal("session.refresh", Assert.Single(sessions.AtomicRotationAuditEvents).EventType);
    }

    [Fact]
    public async Task ReplayRevokesSessionFamilyAndWritesAuditEvent()
    {
        const string oldToken = "refresh-token-replay-test";
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow);
        account.VerifyPhone();
        var sessions = new FakeSessionRepository();
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(oldToken)));
        var currentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("current-refresh-token-after-rotation")));
        var session = StudentSession.Create(account.Id, currentHash, now, now.AddDays(30));
        sessions.AddedSessions.Add(session);
        sessions.ConsumedTokens.Add(new ConsumedStudentRefreshToken(hash, session.Id, session.TokenFamilyId, account.Id, now, now.AddDays(30)));
        var audit = new FakeAuditRepository();
        var service = new StudentSessionService(new FakeAccountRepository(account), sessions, audit, new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now.AddMinutes(1)));

        var result = await service.RotateAsync(oldToken, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(result);
        Assert.NotNull(session.RevokedAt);
        var reuseAudit = Assert.Single(sessions.AtomicRevocationAuditEvents);
        Assert.Equal("session.refresh_reuse", reuseAudit.EventType);
        Assert.Equal("detected", reuseAudit.Outcome);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public async Task RefreshRejectsSuspendedStudentAndRevokesItsTokenFamily()
    {
        const string oldToken = "refresh-token-for-suspended-account";
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var account = StudentAccount.Create("+989123456789", now.AddDays(-10));
        account.VerifyPhone();
        var sessions = new FakeSessionRepository();
        var audit = new FakeAuditRepository();
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(oldToken)));
        var session = StudentSession.Create(account.Id, tokenHash, now, now.AddDays(30));
        sessions.AddedSessions.Add(session);
        var service = new StudentSessionService(
            new FakeAccountRepository(account), sessions, audit, new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now));

        account.Suspend();
        var result = await service.RotateAsync(oldToken, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(result);
        Assert.NotNull(session.RevokedAt);
        var denial = Assert.Single(sessions.AtomicRevocationAuditEvents);
        Assert.Equal("session.refresh_denied", denial.EventType);
        Assert.Equal("account_inactive", denial.Outcome);
        Assert.Equal(account.Id, denial.AccountId);
        Assert.Equal(session.Id, denial.SessionId);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public async Task SignInRejectsMalformedPhoneOrCodeBeforeOtpVerification()
    {
        var accounts = new FakeAccountRepository();
        var otp = new FakeOtpService { VerificationResult = true };
        var sessions = new FakeSessionRepository();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        var signIn = new StudentSignInService(accounts, otp, new StudentSessionService(accounts, sessions, new FakeAuditRepository(), new FakeRefreshTokenRecoveryProtector(), clock));

        var result = await signIn.SignInAsync("09123456789", "12345", null, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, otp.VerifyCalls);
        Assert.Empty(sessions.AddedSessions);
    }

    [Fact]
    public async Task RequestCodeDoesNotIssueOtpForInactiveAccount()
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow);
        var accounts = new FakeAccountRepository(account);
        var otp = new FakeOtpService();
        var sessions = new FakeSessionRepository();
        var signIn = new StudentSignInService(accounts, otp,
            new StudentSessionService(accounts, sessions, new FakeAuditRepository(), new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(DateTimeOffset.UtcNow)));

        await signIn.RequestCodeAsync(account.PhoneNumberE164, CancellationToken.None);

        Assert.Equal(0, otp.RequestCalls);
    }

    [Fact]
    public async Task ActiveSessionListingMarksCurrentSessionAndExcludesExpiredSessions()
    {
        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
        account.VerifyPhone();
        var sessions = new FakeSessionRepository();
        var current = StudentSession.Create(account.Id, new string('a', 64), now.AddHours(-2), now.AddDays(30), "This device");
        var other = StudentSession.Create(account.Id, new string('b', 64), now.AddHours(-1), now.AddDays(30), "Tablet");
        var expired = StudentSession.Create(account.Id, new string('c', 64), now.AddDays(-31), now.AddDays(-1), "Expired");
        sessions.AddedSessions.AddRange([current, other, expired]);
        var service = new StudentSessionService(new FakeAccountRepository(account), sessions,
            new FakeAuditRepository(), new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now));

        var result = await service.ListActiveSessionsAsync(account.Id, current.Id, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.True(result.Single(x => x.SessionId == current.Id).IsCurrent);
        Assert.False(result.Single(x => x.SessionId == other.Id).IsCurrent);
        Assert.Equal("This device", result.Single(x => x.SessionId == current.Id).DeviceLabel);
    }

    [Fact]
    public async Task LogoutAllRevokesEveryAccountSessionAndWritesOneAuditEvent()
    {
        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
        account.VerifyPhone();
        var sessions = new FakeSessionRepository();
        var first = StudentSession.Create(account.Id, new string('d', 64), now.AddHours(-2), now.AddDays(30));
        var second = StudentSession.Create(account.Id, new string('e', 64), now.AddHours(-1), now.AddDays(30));
        sessions.AddedSessions.AddRange([first, second]);
        var service = new StudentSessionService(new FakeAccountRepository(account), sessions,
            new FakeAuditRepository(), new FakeRefreshTokenRecoveryProtector(), new FixedTimeProvider(now));

        var revoked = await service.RevokeAllSessionsAsync(account.Id, CancellationToken.None);

        Assert.Equal(2, revoked);
        Assert.NotNull(first.RevokedAt);
        Assert.NotNull(second.RevokedAt);
        Assert.Equal("session.logout_all", Assert.Single(sessions.AtomicRevocationAuditEvents).EventType);
    }

    private sealed class FakeRefreshTokenRecoveryProtector : IStudentRefreshTokenRecoveryProtector
    {
        public ProtectedStudentRefreshToken Protect(string tokenHash, Guid sessionId, Guid tokenFamilyId,
            Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt, string rawRefreshToken) =>
            new("test-key", [1, 2, 3], new byte[12], new byte[16]);

        public string Unprotect(string keyId, string tokenHash, Guid sessionId, Guid tokenFamilyId,
            Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt,
            byte[] ciphertext, byte[] nonce, byte[] tag) => "recovered-refresh-token";
    }

    private sealed class FakeAuditRepository : ISecurityAuditRepository
    {
        public List<SecurityAuditEvent> Events { get; } = [];
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAccountRepository(StudentAccount? account = null) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(account?.PhoneNumberE164 == phoneNumberE164);

        public Task AddAsync(StudentAccount newAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(account?.Id == accountId ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(account?.PhoneNumberE164 == phoneNumberE164 ? account : null);
        public Task UpdateAsync(StudentAccount updatedAccount, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId,
            string expectedCurrentPhoneNumberE164, string newPhoneNumberE164, DateTimeOffset changedAt,
            Func<CancellationToken, Task<bool>> verifyOwnershipCodes, CancellationToken cancellationToken)
        {
            if (account?.Id != accountId || account.Status != StudentAccountStatus.Active ||
                account.PhoneNumberE164 != expectedCurrentPhoneNumberE164 ||
                account.PhoneNumberE164 == newPhoneNumberE164)
                return Task.FromResult(false);
            account.ChangePhoneNumber(newPhoneNumberE164);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeOtpService : IOneTimePasswordService
    {
        public bool VerificationResult { get; init; }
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
            return Task.FromResult(VerificationResult);
        }
    }

    private sealed class FakeSessionRepository : IStudentSessionRepository
    {
        public List<StudentSession> AddedSessions { get; } = [];
        public List<ConsumedStudentRefreshToken> ConsumedTokens { get; } = [];
        public bool UpdateResult { get; init; } = true;
        public int UpdateCalls { get; private set; }
        public int RotateWithHistoryCalls { get; private set; }
        public List<SecurityAuditEvent> AtomicRotationAuditEvents { get; } = [];
        public List<SecurityAuditEvent> AtomicCreateAuditEvents { get; } = [];
        public List<SecurityAuditEvent> AtomicRevocationAuditEvents { get; } = [];

        public Task<bool> AddWithinDeviceLimitAndAuditAsync(StudentSession session, SecurityAuditEvent auditEvent,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            AddedSessions.Add(session);
            AtomicCreateAuditEvents.Add(auditEvent);
            return Task.FromResult(true);
        }

        public Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
            StudentSession session, SecurityAuditEvent auditEvent, string expectedPhoneNumberE164,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit,
            Func<CancellationToken, Task<bool>> verifyOtp, CancellationToken cancellationToken)
        {
            var activeCount = AddedSessions.Count(x => x.StudentAccountId == session.StudentAccountId &&
                x.RevokedAt is null && x.RefreshTokenExpiresAt > now && x.LastActivityAt > now - inactivityLimit);
            if (activeCount >= maximumActiveSessions)
                return Task.FromResult(false);

            return AddAfterVerificationAsync();

            async Task<bool> AddAfterVerificationAsync()
            {
                if (!await verifyOtp(cancellationToken))
                    return false;
                AddedSessions.Add(session);
                AtomicCreateAuditEvents.Add(auditEvent);
                return true;
            }
        }

        public Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(AddedSessions.SingleOrDefault(x => x.Id == sessionId));

        public Task<StudentSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(AddedSessions.SingleOrDefault(x => x.RefreshTokenHash == refreshTokenHash));

        public Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            AddedSessions.SingleOrDefault(x => x.Id == sessionId)?.Revoke(revokedAt);
            AtomicRevocationAuditEvents.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(StudentSession session, CancellationToken cancellationToken)
        {
            UpdateCalls++;
            return Task.FromResult(UpdateResult);
        }

        public Task<bool> RotateWithHistoryAndAuditAsync(StudentSession session, ConsumedStudentRefreshToken consumedToken, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            RotateWithHistoryCalls++;
            if (UpdateResult) { ConsumedTokens.Add(consumedToken); AtomicRotationAuditEvents.Add(auditEvent); }
            return Task.FromResult(UpdateResult);
        }

        public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(ConsumedTokens.SingleOrDefault(x => x.TokenHash == tokenHash));

        public Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(Guid studentAccountId, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StudentSession>>(AddedSessions
                .Where(x => x.StudentAccountId == studentAccountId && x.IsUsable(now, inactivityLimit))
                .ToArray());

        public Task<int> RevokeAllForAccountAndAuditAsync(Guid studentAccountId, DateTimeOffset revokedAt,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            var active = AddedSessions.Where(x => x.StudentAccountId == studentAccountId && x.RevokedAt is null).ToArray();
            foreach (var session in active) session.Revoke(revokedAt);
            AtomicRevocationAuditEvents.Add(auditEvent);
            return Task.FromResult(active.Length);
        }

        public Task<bool> IsActiveAsync(Guid studentAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(AddedSessions.Any(x => x.Id == sessionId && x.StudentAccountId == studentAccountId && x.RevokedAt is null));

        public Task RevokeTokenFamilyAndAuditAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            foreach (var session in AddedSessions.Where(x => x.TokenFamilyId == tokenFamilyId && x.RevokedAt == null))
                session.Revoke(revokedAt);
            AtomicRevocationAuditEvents.Add(auditEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
