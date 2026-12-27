using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class AdminSignInServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SignInRequiresValidPasswordAndTotpBeforeCreatingSession()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var (service, accountRepository, audit) = CreateService(account, sessions, new FakeRecoveryCodes());

        var denied = await service.SignInAsync("admin", "wrong password", "123456", null, CancellationToken.None);
        var accepted = await service.SignInAsync("ADMIN", "correct password", "123456", "Windows", CancellationToken.None);

        Assert.Null(denied);
        Assert.NotNull(accepted);
        Assert.Equal(1, sessions.CreateCalls);
        Assert.Equal(account.Id, accepted!.AdminAccountId);
        Assert.Equal(1, accountRepository.TotpConsumeCalls);
        Assert.Equal(1, accountRepository.ClearFailedSignInCalls);
        Assert.Contains(audit.Events, item => item.EventType == "admin.sign_in.success" && item.AccountId == account.Id);
    }

    [Fact]
    public async Task FailedPasswordOrTotpAttemptsAreRecordedAgainstKnownAccount()
    {
        var account = CreateActiveAdmin();
        var (service, accountRepository, _) = CreateService(account, new FakeSessions(), new FakeRecoveryCodes());

        await service.SignInAsync("admin", "wrong password", "123456", null, CancellationToken.None);
        await service.SignInAsync("admin", "correct password", "000000", null, CancellationToken.None);

        Assert.Equal(2, accountRepository.FailedSignInCalls);
        Assert.Equal(0, accountRepository.ClearFailedSignInCalls);
    }

    [Fact]
    public async Task SameTotpTimeStepCannotBeUsedForTwoAdministratorSignIns()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var (service, accountRepository, _) = CreateService(account, sessions, new FakeRecoveryCodes());

        var first = await service.SignInAsync("admin", "correct password", "123456", null, CancellationToken.None);
        var replay = await service.SignInAsync("admin", "correct password", "123456", null, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Null(replay);
        Assert.Equal(1, sessions.CreateCalls);
        Assert.Equal(2, accountRepository.TotpConsumeCalls);
    }

    [Fact]
    public async Task RecoveryCodeSignInConsumesCodeExactlyOnce()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions();
        var recoveryCodes = new FakeRecoveryCodes();
        var (service, _, audit) = CreateService(account, sessions, recoveryCodes);

        var first = await service.SignInWithRecoveryCodeAsync(
            "admin", "correct password", "RECOVERY-CODE", null, CancellationToken.None);
        var replay = await service.SignInWithRecoveryCodeAsync(
            "admin", "correct password", "RECOVERY-CODE", null, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Null(replay);
        Assert.Equal(2, recoveryCodes.ConsumeCalls);
        Assert.Equal(1, sessions.CreateCalls);
        Assert.Equal(1, recoveryCodes.RevokeCalls);
        Assert.Equal(10, recoveryCodes.AddedCodes);
        Assert.Equal(10, first!.RecoveryCodes?.Count);
        Assert.Contains(audit.Events, item => item.EventType == "admin.recovery_sign_in.success" &&
            item.AccountId == account.Id && item.SessionId == first.SessionId);
    }

    [Fact]
    public async Task TotpStepIsRolledBackWhenSessionCreationFails()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions { AllowCreate = false };
        var (service, accountRepository, _) = CreateService(account, sessions, new FakeRecoveryCodes());

        var failed = await service.SignInAsync("admin", "correct password", "123456", null, CancellationToken.None);
        sessions.AllowCreate = true;
        var retried = await service.SignInAsync("admin", "correct password", "123456", null, CancellationToken.None);

        Assert.Null(failed);
        Assert.NotNull(retried);
        Assert.Equal(2, accountRepository.TotpConsumeCalls);
        Assert.Equal(2, sessions.CreateCalls);
    }

    [Fact]
    public async Task RecoveryCodeIsRolledBackWhenSessionCreationFails()
    {
        var account = CreateActiveAdmin();
        var sessions = new FakeSessions { AllowCreate = false };
        var recoveryCodes = new FakeRecoveryCodes();
        var (service, _, _) = CreateService(account, sessions, recoveryCodes);

        var failed = await service.SignInWithRecoveryCodeAsync(
            "admin", "correct password", "RECOVERY-CODE", null, CancellationToken.None);
        sessions.AllowCreate = true;
        var retried = await service.SignInWithRecoveryCodeAsync(
            "admin", "correct password", "RECOVERY-CODE", null, CancellationToken.None);

        Assert.Null(failed);
        Assert.NotNull(retried);
        Assert.Equal(2, recoveryCodes.ConsumeCalls);
        Assert.Equal(2, sessions.CreateCalls);
    }

    [Fact]
    public async Task SuspendedAdministratorCannotSignInEvenWithValidCredentials()
    {
        var account = CreateActiveAdmin();
        account.Suspend(Now);
        var sessions = new FakeSessions();
        var (service, _, _) = CreateService(account, sessions, new FakeRecoveryCodes());

        var result = await service.SignInAsync("admin", "correct password", "123456", null, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, sessions.CreateCalls);
    }

    private static AdminAccount CreateActiveAdmin()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        account.SetPendingTotpSecret("encrypted-secret", Now);
        account.EnableTotp(Now.AddMinutes(1));
        return account;
    }

    private static (AdminSignInService Service, FakeAccounts AccountRepository, FakeAudit Audit) CreateService(
        AdminAccount account, FakeSessions sessions, FakeRecoveryCodes recoveryCodes)
    {
        var accounts = new FakeAccounts(account);
        var audit = new FakeAudit();
        var identityTransaction = new FakeIdentityTransaction(() =>
        {
            accounts.BeginTransaction();
            recoveryCodes.BeginTransaction();
        }, () =>
        {
            accounts.Rollback();
            recoveryCodes.Rollback();
        });
        var service = new AdminSignInService(
            accounts,
            new FakePasswordHasher(),
            new FakeTotp(),
            recoveryCodes,
            new FakeRecoveryCodeGenerator(),
            new AdminSessionService(accounts, sessions, audit, identityTransaction, new FixedTimeProvider(Now)),
            audit,
            identityTransaction,
            new FixedTimeProvider(Now));
        return (service, accounts, audit);
    }

    private sealed class FakeAccounts(AdminAccount account) : IAdminAccountRepository
    {
        private long? _lastTotpStep;
        public int TotpConsumeCalls { get; private set; }
        public int FailedSignInCalls { get; private set; }
        public int ClearFailedSignInCalls { get; private set; }
        private long? _previousTotpStep;

        public void BeginTransaction() => _previousTotpStep = _lastTotpStep;
        public void Rollback() => _lastTotpStep = _previousTotpStep;

        public Task<bool> TryConsumeTotpStepAsync(Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken)
        {
            TotpConsumeCalls++;
            if (adminAccountId != account.Id || (_lastTotpStep is not null && _lastTotpStep >= timeStep))
                return Task.FromResult(false);
            _lastTotpStep = timeStep;
            return Task.FromResult(true);
        }

        public Task<AdminAccount?> GetByIdAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(account.Id == adminAccountId ? account : null);

        public Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(account.NormalizedUsername == normalizedUsername ? account : null);

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
        public Task RegisterFailedSignInAsync(Guid adminAccountId, DateTimeOffset failedAt, CancellationToken cancellationToken)
        {
            if (adminAccountId == account.Id) FailedSignInCalls++;
            return Task.CompletedTask;
        }
        public Task ClearFailedSignInAttemptsAsync(Guid adminAccountId, DateTimeOffset succeededAt, CancellationToken cancellationToken)
        {
            if (adminAccountId == account.Id) ClearFailedSignInCalls++;
            return Task.CompletedTask;
        }
        public Task AddAsync(AdminAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakePasswordHasher : IAdminPasswordHasher
    {
        public string Hash(string password) => "password-hash";
        public bool Verify(string password, string passwordHash) =>
            password == "correct password" && passwordHash == "password-hash";
    }

    private sealed class FakeTotp : IAdminTotpService
    {
        public string GenerateSecret() => "secret";
        public string ProtectSecret(string secret) => "encrypted-secret";
        public string UnprotectSecret(string encryptedSecret) => "secret";
        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now) => secret == "secret" && code == "123456" ? 1234 : null;
        public bool VerifyCode(string secret, string code, DateTimeOffset now) => FindMatchingTimeStep(secret, code, now) is not null;
        public string CreateProvisioningUri(string issuer, string accountName, string secret) => "otpauth://test";
    }

    private sealed class FakeRecoveryCodeGenerator : IAdminRecoveryCodeGenerator
    {
        public IReadOnlyList<string> Generate(int count) => Enumerable.Range(0, count).Select(i => $"CODE-{i}").ToArray();
        public string Hash(string recoveryCode) => $"hash:{recoveryCode}";
    }

    private sealed class FakeRecoveryCodes : IAdminRecoveryCodeRepository
    {
        public int ConsumeCalls { get; private set; }
        private bool _consumed;
        private bool _previousConsumed;
        private int _previousAddedCodes;
        private int _previousRevokeCalls;
        public int AddedCodes { get; private set; }
        public int RevokeCalls { get; private set; }

        public void BeginTransaction()
        {
            _previousConsumed = _consumed;
            _previousAddedCodes = AddedCodes;
            _previousRevokeCalls = RevokeCalls;
        }

        public void Rollback()
        {
            _consumed = _previousConsumed;
            AddedCodes = _previousAddedCodes;
            RevokeCalls = _previousRevokeCalls;
        }

        public Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken)
        {
            AddedCodes += recoveryCodes.Count;
            return Task.CompletedTask;
        }

        public Task<int> RevokeAllUnconsumedAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            RevokeCalls++;
            return Task.FromResult(RevokeCalls);
        }

        public Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken)
        {
            ConsumeCalls++;
            if (_consumed || codeHash != "hash:RECOVERY-CODE") return Task.FromResult(false);
            _consumed = true;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeSessions : IAdminSessionRepository
    {
        public int CreateCalls { get; private set; }
        public bool AllowCreate { get; set; } = true;

        public Task<bool> AddWithinDeviceLimitAsync(AdminSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            CreateCalls++;
            return Task.FromResult(AllowCreate);
        }

        public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminSessionSummary>>([]);

        public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) => Task.FromResult<AdminSession?>(null);
        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> RotateWithHistoryAsync(AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) => Task.FromResult<ConsumedAdminRefreshToken?>(null);
        public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeIdentityTransaction(Action begin, Action rollback) : IAdminIdentityTransaction
    {
        private int _depth;

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            Func<T, bool> shouldCommit,
            CancellationToken cancellationToken)
        {
            if (_depth > 0)
            {
                _depth++;
                try
                {
                    return await operation(cancellationToken);
                }
                finally
                {
                    _depth--;
                }
            }

            begin();
            _depth = 1;
            try
            {
                var result = await operation(cancellationToken);
                if (!shouldCommit(result))
                    rollback();
                return result;
            }
            catch
            {
                rollback();
                throw;
            }
            finally
            {
                _depth = 0;
            }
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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
