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
    public async Task RevokedAdministratorSessionCannotRefreshAndDenialIsAudited()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var service = CreateService(account, sessions, audit);
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        var session = sessions.Sessions.Single();
        session.Revoke(Now.AddMinutes(1));

        var result = await service.RotateAsync(created!.RefreshToken, CancellationToken.None);

        Assert.Null(result);
        Assert.Contains(audit.Events, item =>
            item.EventType == "admin.session.refresh_denied" &&
            item.AccountId == account.Id &&
            item.SessionId == session.Id &&
            item.Outcome == "denied");
    }

    [Fact]
    public async Task SuspendedAdministratorRefreshDenialAuditFailureRequestsTransactionRollback()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        var commitsBeforeFailure = transaction.CommitCount;
        var rollbacksBeforeFailure = transaction.RollbackCount;
        account.Suspend(Now.AddMinutes(1));
        audit.ThrowOnAppend = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RotateAsync(created!.RefreshToken, CancellationToken.None));

        Assert.Single(sessions.RevokedFamilies);
        Assert.Equal(rollbacksBeforeFailure + 1, transaction.RollbackCount);
        Assert.Equal(commitsBeforeFailure, transaction.CommitCount);
    }

    [Fact]
    public async Task RevokeAllActiveSessionsRevokesEveryDeviceAndAuditsAtomically()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);

        var first = await service.CreateAsync(account.Id, "Windows", CancellationToken.None);
        var second = await service.CreateAsync(account.Id, "Android", CancellationToken.None);
        Assert.NotNull(first);
        Assert.NotNull(second);
        var commitsBefore = transaction.CommitCount;

        var revoked = await service.RevokeAllActiveAsync(account.Id, first!.SessionId, CancellationToken.None);

        Assert.Equal(2, revoked);
        Assert.All(sessions.Sessions, session => Assert.NotNull(session.RevokedAt));
        var logoutAudit = Assert.Single(audit.Events.Where(item => item.EventType == "admin.session.logout_all"));
        Assert.Equal(account.Id, logoutAudit.AccountId);
        Assert.Equal(first.SessionId, logoutAudit.SessionId);
        Assert.Equal("success", logoutAudit.Outcome);
        Assert.Equal(commitsBefore + 1, transaction.CommitCount);
    }

    [Fact]
    public async Task RevokeAllActiveSessionsAuditFailureRequestsTransactionRollback()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);
        var created = await service.CreateAsync(account.Id, "Windows", CancellationToken.None);
        Assert.NotNull(created);
        var commitsBefore = transaction.CommitCount;
        var rollbacksBefore = transaction.RollbackCount;
        audit.ThrowOnAppend = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RevokeAllActiveAsync(account.Id, created!.SessionId, CancellationToken.None));

        Assert.Equal(rollbacksBefore + 1, transaction.RollbackCount);
        Assert.Equal(commitsBefore, transaction.CommitCount);
    }

    [Fact]
    public async Task ActiveSessionListingIsScopedToTheAdministratorAndExcludesRevokedExpiredAndInactiveSessions()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var service = CreateService(account, sessions, new FakeAudit());
        var otherAdminId = Guid.NewGuid();

        var ownActive = AdminSession.Create(account.Id, new string('A', 64), Now,
            Now.AddDays(10), "Windows");
        var otherAdmin = AdminSession.Create(otherAdminId, new string('B', 64), Now,
            Now.AddDays(10), "Other account");
        var revoked = AdminSession.Create(account.Id, new string('C', 64), Now,
            Now.AddDays(10), "Revoked");
        revoked.Revoke(Now.AddMinutes(1));
        var expired = AdminSession.Create(account.Id, new string('D', 64), Now.AddDays(-40),
            Now.AddDays(-1), "Expired");
        var inactive = AdminSession.Create(account.Id, new string('E', 64), Now.AddDays(-40),
            Now.AddDays(10), "Inactive");

        sessions.Sessions.AddRange([ownActive, otherAdmin, revoked, expired, inactive]);

        var result = await service.GetActiveSessionsAsync(account.Id, CancellationToken.None);

        var listed = Assert.Single(result);
        Assert.Equal(ownActive.Id, listed.SessionId);
        Assert.Equal("Windows", listed.DeviceLabel);
        Assert.Equal(ownActive.CreatedAt, listed.CreatedAt);
        Assert.Equal(ownActive.LastActivityAt, listed.LastActivityAt);
        Assert.Equal(ownActive.RefreshTokenExpiresAt, listed.ExpiresAt);
    }

    [Fact]
    public async Task ActiveSessionListingRejectsAnEmptyAdministratorId()
    {
        var service = CreateService(CreateActiveAdmin(), new FakeSessions(), new FakeAudit());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetActiveSessionsAsync(Guid.Empty, CancellationToken.None));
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
    public async Task SuspendedAdministratorCannotRefreshExistingSessionAndDenialIsAudited()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var service = CreateService(account, sessions, audit);
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        account.Suspend(Now.AddMinutes(1));
        var result = await service.RotateAsync(created!.RefreshToken, CancellationToken.None);

        Assert.Null(result);
        Assert.Single(sessions.RevokedFamilies);
        Assert.Contains(audit.Events, item =>
            item.EventType == "admin.session.refresh_denied" &&
            item.AccountId == account.Id &&
            item.SessionId == sessions.Sessions.Single().Id &&
            item.Outcome == "denied");
    }

    private static AdminAccount CreateActiveAdmin()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        account.SetPendingTotpSecret("encrypted-secret", Now);
        account.EnableTotp(Now.AddMinutes(1));
        return account;
    }

    [Fact]
    public async Task SessionCreationAuditFailureRequestsTransactionRollback()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit { ThrowOnAppend = true };
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(account.Id, null, CancellationToken.None));

        Assert.Equal(1, transaction.RollbackCount);
        Assert.Equal(0, transaction.CommitCount);
    }

    [Fact]
    public async Task RefreshAuditFailureRequestsTransactionRollback()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        var commitsBeforeFailure = transaction.CommitCount;
        var rollbacksBeforeFailure = transaction.RollbackCount;
        audit.ThrowOnAppend = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RotateAsync(created!.RefreshToken, CancellationToken.None));

        Assert.Equal(rollbacksBeforeFailure + 1, transaction.RollbackCount);
        Assert.Equal(commitsBeforeFailure, transaction.CommitCount);
    }

    [Fact]
    public async Task LogoutAuditFailureRequestsTransactionRollback()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(account, sessions, audit, transaction);
        var created = await service.CreateAsync(account.Id, null, CancellationToken.None);
        Assert.NotNull(created);

        var commitsBeforeFailure = transaction.CommitCount;
        var rollbacksBeforeFailure = transaction.RollbackCount;
        audit.ThrowOnAppend = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RevokeByRefreshTokenAsync(created!.RefreshToken, CancellationToken.None));

        Assert.Equal(rollbacksBeforeFailure + 1, transaction.RollbackCount);
        Assert.Equal(commitsBeforeFailure, transaction.CommitCount);
    }

    private static AdminSessionService CreateService(
        AdminAccount account, FakeSessions sessions, FakeAudit audit, IAdminIdentityTransaction? transaction = null) =>
        new(new FakeAccounts(account), sessions, audit, transaction ?? new PassThroughTransaction(), new FixedTimeProvider(Now));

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

        public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(
            Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminSessionSummary>>(Sessions
                .Where(session => session.AdminAccountId == adminAccountId &&
                                  session.RevokedAt is null &&
                                  session.RefreshTokenExpiresAt > now &&
                                  session.LastActivityAt > now - inactivityLimit)
                .Select(session => new AdminSessionSummary(
                    session.Id, session.DeviceLabel, session.CreatedAt, session.LastActivityAt, session.RefreshTokenExpiresAt))
                .ToArray());

        public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(Sessions.SingleOrDefault(session => session.RefreshTokenHash == refreshTokenHash));

        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            Sessions.SingleOrDefault(session => session.Id == sessionId)?.Revoke(revokedAt);
            return Task.CompletedTask;
        }

        public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            var activeSessions = Sessions
                .Where(session => session.AdminAccountId == adminAccountId && session.RevokedAt is null)
                .ToArray();
            foreach (var session in activeSessions)
                session.Revoke(revokedAt);
            return Task.FromResult(activeSessions.Length);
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
        public bool ThrowOnAppend { get; set; }
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            if (ThrowOnAppend) throw new InvalidOperationException("Simulated audit storage failure.");
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }



    private sealed class TrackingTransaction : IAdminIdentityTransaction
    {
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            Func<T, bool> shouldCommit,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await operation(cancellationToken);
                if (shouldCommit(result)) CommitCount++;
                else RollbackCount++;
                return result;
            }
            catch
            {
                RollbackCount++;
                throw;
            }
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
