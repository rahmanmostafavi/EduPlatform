using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class AdminSessionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateRejectsAdministratorWhoHasNotCompletedMfaEnrollment()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        var sessions = new FakeSessions();
        var service = CreateService(account, sessions, new FakeAudit());

        var result = await service.CreateAsync(account.Id, null, CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(sessions.Sessions);
    }

    [Fact]
    public async Task RotationConsumesOldTokenAndReplayRevokesTheWholeTokenFamily()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var service = CreateService(account, sessions, audit);

        var created = await service.CreateAsync(account.Id, "Windows", CancellationToken.None);
        Assert.NotNull(created);
        var rotated = await service.RotateAsync(created!.RefreshToken, CancellationToken.None);

        Assert.NotNull(rotated);
        Assert.NotEqual(created.RefreshToken, rotated!.RefreshToken);
        Assert.Single(sessions.ConsumedTokens);

        var replay = await service.RotateAsync(created.RefreshToken, CancellationToken.None);

        Assert.Null(replay);
        Assert.Single(sessions.RevokedFamilies);
        Assert.Equal(sessions.Sessions.Single().TokenFamilyId, sessions.RevokedFamilies[0]);
        Assert.Contains(audit.Events, item => item.EventType == "admin.session.refresh_reuse");
        Assert.False(sessions.Sessions.Single().IsUsable(Now.AddMinutes(2), TimeSpan.FromDays(30)));
    }

    [Fact]
    public async Task DeviceLimitPreventsCreationOfAnotherSession()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions { AllowCreate = false };
        var service = CreateService(account, sessions, new FakeAudit());

        var result = await service.CreateAsync(account.Id, null, CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(sessions.Sessions);
    }

    [Fact]
    public async Task SuspendedAdministratorCannotRefreshExistingSession()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var service = CreateService(account, sessions, new FakeAudit());
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        account.Suspend(Now.AddMinutes(1));
        var result = await service.RotateAsync(created!.RefreshToken, CancellationToken.None);

        Assert.Null(result);
        Assert.Single(sessions.RevokedFamilies);
    }

    private static AdminAccount CreateActiveAdmin()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        account.SetPendingTotpSecret("encrypted-secret", Now);
        account.EnableTotp(Now.AddMinutes(1));
        return account;
    }

    private static AdminSessionService CreateService(
        AdminAccount account, FakeSessions sessions, FakeAudit audit) =>
        new(new FakeAccounts(account), sessions, audit, new PassThroughTransaction(), new FixedTimeProvider(Now));

    private sealed class FakeAccounts(AdminAccount account) : IAdminAccountRepository
    {
        public Task<AdminAccount?> GetByIdAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(account.Id == adminAccountId ? account : null);

        public Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(account.NormalizedUsername == normalizedUsername ? account : null);

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
        public Task AddAsync(AdminAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> TryConsumeTotpStepAsync(Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FakeSessions : IAdminSessionRepository
    {
        public bool AllowCreate { get; init; } = true;
        public List<AdminSession> Sessions { get; } = [];
        public List<ConsumedAdminRefreshToken> ConsumedTokens { get; } = [];
        public List<Guid> RevokedFamilies { get; } = [];

        public Task<bool> AddWithinDeviceLimitAsync(
            AdminSession session, int maximumActiveSessions, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            if (!AllowCreate) return Task.FromResult(false);
            Sessions.Add(session);
            return Task.FromResult(true);
        }

        public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(Sessions.SingleOrDefault(session => session.RefreshTokenHash == refreshTokenHash));

        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            Sessions.SingleOrDefault(session => session.Id == sessionId)?.Revoke(revokedAt);
            return Task.CompletedTask;
        }

        public Task<bool> RotateWithHistoryAsync(
            AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken)
        {
            ConsumedTokens.Add(consumedToken);
            return Task.FromResult(true);
        }

        public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(ConsumedTokens.SingleOrDefault(token => token.TokenHash == tokenHash));

        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            RevokedFamilies.Add(tokenFamilyId);
            foreach (var session in Sessions.Where(session => session.TokenFamilyId == tokenFamilyId))
                session.Revoke(revokedAt);
            return Task.CompletedTask;
        }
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


    private sealed class PassThroughTransaction : IAdminIdentityTransaction
    {
        public Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            Func<T, bool> shouldCommit,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
