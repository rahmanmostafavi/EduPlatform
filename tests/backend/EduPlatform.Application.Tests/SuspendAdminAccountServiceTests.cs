using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class SuspendAdminAccountServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SuspensionRevokesAllTargetSessionsAndWritesActorAttributedAuditInOneTransaction()
    {
        var actor = CreateActiveAdmin("actor");
        var target = CreateActiveAdmin("target");
        var accounts = new FakeAccounts(actor, target);
        var sessions = new FakeSessions { ActiveSessionCount = 3 };
        var audit = new FakeAudit();
        var transaction = new TrackingTransaction();
        var service = CreateService(accounts, sessions, audit, transaction);

        var changed = await service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), target.Id, "Security review requested suspension", CancellationToken.None);

        Assert.True(changed);
        Assert.Equal(AdminAccountStatus.Suspended, target.Status);
        Assert.Equal(1, accounts.SaveCount);
        Assert.Equal(target.Id, sessions.RevokedAccountId);
        Assert.Equal(3, sessions.RevokedCount);
        var item = Assert.Single(audit.Events);
        Assert.Equal("admin.account.suspended", item.EventType);
        Assert.Equal(actor.Id, item.ActorAdminAccountId);
        Assert.Equal(target.Id, item.TargetAdminAccountId);
        Assert.Equal(target.Id, item.AccountId);
        Assert.Equal("admin.account.suspend", item.Operation);
        Assert.Equal("admin-account", item.ResourceType);
        Assert.Equal(target.Id, item.ResourceId);
        Assert.Equal("Security review requested suspension", item.Reason);
        Assert.Equal("success", item.Outcome);
        Assert.Equal(1, transaction.CommitCount);
        Assert.Equal(0, transaction.RollbackCount);
    }

    [Fact]
    public async Task AuditFailureRequestsRollbackAndDoesNotCommitSuspensionTransaction()
    {
        var actor = CreateActiveAdmin("actor");
        var target = CreateActiveAdmin("target");
        var accounts = new FakeAccounts(actor, target);
        var sessions = new FakeSessions { ActiveSessionCount = 2 };
        var audit = new FakeAudit { ThrowOnAppend = true };
        var transaction = new TrackingTransaction();
        var service = CreateService(accounts, sessions, audit, transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), target.Id, "Security review", CancellationToken.None));

        Assert.Equal(1, transaction.RollbackCount);
        Assert.Equal(0, transaction.CommitCount);
    }

    [Fact]
    public async Task SuspensionRejectsInactiveActorSessionBeforeChangingTarget()
    {
        var actor = CreateActiveAdmin("actor");
        var target = CreateActiveAdmin("target");
        var service = CreateService(
            new FakeAccounts(actor, target), new FakeSessions(), new FakeAudit(),
            new TrackingTransaction(), actorSessionActive: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), target.Id, "Security review", CancellationToken.None));

        Assert.Equal(AdminAccountStatus.Active, target.Status);
    }

    [Fact]
    public async Task SuspensionRejectsSelfSuspensionAndInvalidReasons()
    {
        var actor = CreateActiveAdmin("actor");
        var service = CreateService(new FakeAccounts(actor), new FakeSessions(), new FakeAudit(),
            new TrackingTransaction());

        await Assert.ThrowsAsync<ArgumentException>(() => service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), actor.Id, "Self suspension", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), Guid.NewGuid(), " ", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ExecuteAsync(
            actor.Id, Guid.NewGuid(), Guid.NewGuid(), new string('x', 301), CancellationToken.None));
    }

    private static AdminAccount CreateActiveAdmin(string username)
    {
        var account = AdminAccount.Create(username, "password-hash", Now);
        account.SetPendingTotpSecret("encrypted-secret", Now);
        account.EnableTotp(Now);
        return account;
    }

    private static SuspendAdminAccountService CreateService(
        FakeAccounts accounts,
        FakeSessions sessions,
        FakeAudit audit,
        TrackingTransaction transaction,
        bool actorSessionActive = true)
    {
        var authorization = new AdminAuthorizationService(
            new FakeAuthorizationRepository(actorSessionActive), new FixedTimeProvider(Now));
        return new SuspendAdminAccountService(
            accounts, sessions, audit, transaction, authorization, new FixedTimeProvider(Now));
    }

    private sealed class FakeAccounts(params AdminAccount[] values) : IAdminAccountRepository
    {
        private readonly Dictionary<Guid, AdminAccount> _accounts = values.ToDictionary(x => x.Id);
        public int SaveCount { get; private set; }

        public Task<AdminAccount?> GetByIdAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.GetValueOrDefault(adminAccountId));

        public Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.Values.SingleOrDefault(x => x.NormalizedUsername == normalizedUsername));

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(_accounts.Count > 0);
        public Task AddAsync(AdminAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
        public Task<bool> TryConsumeTotpStepAsync(Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FakeSessions : IAdminSessionRepository
    {
        public int ActiveSessionCount { get; init; }
        public Guid? RevokedAccountId { get; private set; }
        public int RevokedCount { get; private set; }

        public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            RevokedAccountId = adminAccountId;
            RevokedCount = ActiveSessionCount;
            return Task.FromResult(ActiveSessionCount);
        }

        public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> AddWithinDeviceLimitAsync(AdminSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> RotateWithHistoryAsync(AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAudit : ISecurityAuditRepository
    {
        public List<SecurityAuditEvent> Events { get; } = [];
        public bool ThrowOnAppend { get; init; }
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            if (ThrowOnAppend) throw new InvalidOperationException("Simulated audit storage failure.");
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAuthorizationRepository(bool sessionActive) : IAdminAuthorizationRepository
    {
        public Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(sessionActive);
        public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<bool> AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);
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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
