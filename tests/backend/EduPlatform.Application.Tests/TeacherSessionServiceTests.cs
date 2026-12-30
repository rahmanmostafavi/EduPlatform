using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class TeacherSessionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateRejectsNonActiveOrMissingTeacherAccount()
    {
        var accounts = new FakeAccounts(null);
        var sessions = new FakeSessions();
        var service = CreateService(accounts, sessions, new FakeAudit());

        Assert.Null(await service.CreateAsync(Guid.NewGuid(), null, CancellationToken.None));
        Assert.Empty(sessions.Items);
    }

    [Fact]
    public async Task CreateStoresHashAndReturnsOpaqueRefreshToken()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.VerifyPhone();
        var sessions = new FakeSessions();
        var service = CreateService(new FakeAccounts(account), sessions, new FakeAudit());

        var result = await service.CreateAsync(account.Id, "Desktop", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Single(sessions.Items);
        Assert.NotEqual(result.RefreshToken, sessions.Items[0].RefreshTokenHash);
        Assert.Equal(account.Id, result.TeacherAccountId);
    }

    [Fact]
    public async Task RotateDetectsReplayAndRevokesTokenFamily()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.VerifyPhone();
        var sessions = new FakeSessions();
        var service = CreateService(new FakeAccounts(account), sessions, new FakeAudit());
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        var rotated = await service.RotateAsync(created.RefreshToken, CancellationToken.None);
        Assert.NotNull(rotated);
        Assert.NotEqual(created.RefreshToken, rotated.RefreshToken);

        var replay = await service.RotateAsync(created.RefreshToken, CancellationToken.None);

        Assert.Null(replay);
        Assert.Contains(sessions.Items, x => x.RevokedAt is not null);
    }

    [Fact]
    public async Task RotateRejectsAndRevokesSessionsForSuspendedTeacherAccount()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.VerifyPhone();
        var sessions = new FakeSessions();
        var service = CreateService(new FakeAccounts(account), sessions, new FakeAudit());
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        account.Suspend();
        var rotated = await service.RotateAsync(created.RefreshToken, CancellationToken.None);

        Assert.Null(rotated);
        Assert.Single(sessions.Items);
        Assert.NotNull(sessions.Items[0].RevokedAt);
    }

    [Fact]
    public async Task ConcurrentRefreshRaceRevokesTheTokenFamily()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", Now);
        account.VerifyPhone();
        var sessions = new FakeSessions();
        var service = CreateService(new FakeAccounts(account), sessions, new FakeAudit());
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        sessions.FailRotation = true;
        var result = await service.RotateAsync(created.RefreshToken, CancellationToken.None);

        Assert.Null(result);
        Assert.NotEmpty(sessions.Items);
        Assert.All(sessions.Items, session => Assert.NotNull(session.RevokedAt));
    }

    private static TeacherSessionService CreateService(FakeAccounts accounts, FakeSessions sessions, FakeAudit audit) =>
        new(accounts, sessions, audit, new FixedTimeProvider(Now));

    private sealed class FakeAccounts(TeacherAccount? account) : ITeacherAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(TeacherAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken) => Task.FromResult(account?.Id == teacherProfileId ? account : null);
        public Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult<TeacherAccount?>(null);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeSessions : ITeacherSessionRepository
    {
        public List<TeacherSession> Items { get; } = [];
        public bool FailRotation { get; set; }
        private readonly Dictionary<string, ConsumedTeacherRefreshToken> _consumed = new();

        public Task<bool> AddWithinDeviceLimitAsync(TeacherSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            Items.Add(session);
            return Task.FromResult(true);
        }

        public Task<TeacherSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(x => x.RefreshTokenHash == refreshTokenHash));

        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            Items.SingleOrDefault(x => x.Id == sessionId)?.Revoke(revokedAt);
            return Task.CompletedTask;
        }

        public Task<bool> RotateWithHistoryAsync(TeacherSession session, ConsumedTeacherRefreshToken consumedToken, CancellationToken cancellationToken)
        {
            if (FailRotation) return Task.FromResult(false);
            _consumed.Add(consumedToken.TokenHash, consumedToken);
            return Task.FromResult(true);
        }

        public Task<ConsumedTeacherRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(_consumed.GetValueOrDefault(tokenHash));

        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            foreach (var item in Items.Where(x => x.TokenFamilyId == tokenFamilyId)) item.Revoke(revokedAt);
            return Task.CompletedTask;
        }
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
