using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class StudentSessionServiceRefreshRecoveryTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SameRequestIdRecoversTheExactReplacementAfterLostResponse()
    {
        var fixture = new Fixture();
        var requestId = Guid.NewGuid();

        var first = await fixture.Service.RotateAsync(fixture.OriginalToken, requestId, CancellationToken.None);
        var retry = await fixture.Service.RotateAsync(fixture.OriginalToken, requestId, CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(retry);
        Assert.Equal(first.RefreshToken, retry.RefreshToken);
        Assert.Equal(1, fixture.Repository.RotationCount);
        Assert.Equal(0, fixture.Repository.RevocationCount);
        Assert.Contains(fixture.Audit.Events, x => x.EventType == "session.refresh_recovered");
    }

    [Fact]
    public async Task ReuseWithDifferentRequestIdRevokesTheWholeTokenFamily()
    {
        var fixture = new Fixture();

        var first = await fixture.Service.RotateAsync(
            fixture.OriginalToken, Guid.NewGuid(), CancellationToken.None);
        var replay = await fixture.Service.RotateAsync(
            fixture.OriginalToken, Guid.NewGuid(), CancellationToken.None);

        Assert.NotNull(first);
        Assert.Null(replay);
        Assert.Equal(1, fixture.Repository.RotationCount);
        Assert.Equal(1, fixture.Repository.RevocationCount);
        Assert.NotNull(fixture.Repository.Session.RevokedAt);
        Assert.Contains(fixture.Repository.AuditEvents, x => x.EventType == "session.refresh_reuse");
    }

    private sealed class Fixture
    {
        public string OriginalToken { get; } = "student-refresh-token-original";
        public StudentSession Session { get; }
        public FakeRepository Repository { get; }
        public FakeAudit Audit { get; } = new();
        public StudentSessionService Service { get; }

        public Fixture()
        {
            var account = StudentAccount.Create("+989123456789", Now.AddDays(-1));
            account.VerifyPhone();
            Session = StudentSession.Create(account.Id, Hash(OriginalToken), Now.AddMinutes(-1), Now.AddDays(30));
            Repository = new FakeRepository(Session);
            Service = new StudentSessionService(
                new FakeAccounts(account), Repository, Audit, new TestProtector(), new FixedTimeProvider(Now));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeAccounts(StudentAccount account) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(StudentAccount value, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(account.Id == accountId ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task UpdateAsync(StudentAccount value, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(Guid accountId, string expectedCurrentPhoneNumberE164,
            string newPhoneNumberE164, DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeAudit : ISecurityAuditRepository
    {
        public List<SecurityAuditEvent> Events { get; } = [];
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class TestProtector : IStudentRefreshTokenRecoveryProtector
    {
        public ProtectedStudentRefreshToken Protect(string tokenHash, Guid sessionId, Guid tokenFamilyId,
            Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt, string rawRefreshToken) =>
            new("test-key", Encoding.UTF8.GetBytes(rawRefreshToken), new byte[12], new byte[16]);

        public string Unprotect(string keyId, string tokenHash, Guid sessionId, Guid tokenFamilyId,
            Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt,
            byte[] ciphertext, byte[] nonce, byte[] tag) => Encoding.UTF8.GetString(ciphertext);
    }

    private sealed class FakeRepository(StudentSession session) : IStudentSessionRepository
    {
        private ConsumedStudentRefreshToken? _consumed;
        public StudentSession Session { get; } = session;
        public int RotationCount { get; private set; }
        public int RevocationCount { get; private set; }
        public List<SecurityAuditEvent> AuditEvents { get; } = [];

        public Task<StudentSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(Session.RefreshTokenHash == refreshTokenHash && Session.RevokedAt is null ? Session : null);
        public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<ConsumedStudentRefreshToken?>(_consumed?.TokenHash == tokenHash ? _consumed : null);
        public Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(Session.Id == sessionId ? Session : null);

        public Task<bool> RotateWithHistoryAndAuditAsync(StudentSession value, ConsumedStudentRefreshToken consumedToken,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            RotationCount++;
            _consumed = consumedToken;
            return Task.FromResult(true);
        }

        public Task RevokeTokenFamilyAndAuditAsync(Guid tokenFamilyId, DateTimeOffset revokedAt,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            AuditEvents.Add(auditEvent);
            if (Session.TokenFamilyId == tokenFamilyId)
            {
                Session.Revoke(revokedAt);
                RevocationCount++;
            }
            return Task.CompletedTask;
        }

        public Task<bool> AddWithinDeviceLimitAndAuditAsync(StudentSession value, SecurityAuditEvent auditEvent,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(StudentSession value, SecurityAuditEvent auditEvent,
            string expectedPhoneNumberE164, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit,
            Func<CancellationToken, Task<bool>> verifyOtp, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(StudentSession value, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> IsActiveAsync(Guid studentAccountId, Guid sessionId, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(Guid studentAccountId, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> RevokeAllForAccountAndAuditAsync(Guid studentAccountId, DateTimeOffset revokedAt,
            SecurityAuditEvent auditEvent, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
