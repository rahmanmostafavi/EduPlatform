using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class AdminMfaEnrollmentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConfirmEnablesMfaRecordsAcceptedTotpStepAndIssuesTenRecoveryCodesInsideTransaction()
    {
        var account = CreatePendingAdmin();
        var accounts = new FakeAccounts(account);
        var recoveryCodes = new FakeRecoveryCodes();
        var audit = new FakeAudit();
        var transaction = new FakeIdentityTransaction();
        var service = CreateService(accounts, recoveryCodes, audit, transaction);

        var issuedCodes = await service.ConfirmAsync(account.Id, "123456", CancellationToken.None);

        Assert.Equal(10, issuedCodes.Count);
        Assert.Equal(AdminAccountStatus.Active, account.Status);
        Assert.Equal(1234, account.LastTotpAcceptedStep);
        Assert.Equal(10, recoveryCodes.AddedCodes);
        Assert.Equal(1, audit.AppendCalls);
        Assert.Equal(1, transaction.ExecuteCalls);
        Assert.Equal(1, transaction.CommitCalls);
        Assert.Equal(0, transaction.RollbackCalls);
        Assert.Equal("admin.mfa.enrolled", audit.LastEventType);
    }

    [Fact]
    public async Task InvalidTotpDoesNotActivateAccountOrWriteRecoveryCodesOrAudit()
    {
        var account = CreatePendingAdmin();
        var accounts = new FakeAccounts(account);
        var recoveryCodes = new FakeRecoveryCodes();
        var audit = new FakeAudit();
        var transaction = new FakeIdentityTransaction();
        var service = CreateService(accounts, recoveryCodes, audit, transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync(account.Id, "000000", CancellationToken.None));

        Assert.Equal(AdminAccountStatus.PendingMfaEnrollment, account.Status);
        Assert.Null(account.LastTotpAcceptedStep);
        Assert.Equal(0, recoveryCodes.AddedCodes);
        Assert.Equal(0, audit.AppendCalls);
        Assert.Equal(0, transaction.ExecuteCalls);
    }

    [Fact]
    public async Task AuditFailurePropagatesFromAtomicEnrollmentOperation()
    {
        var account = CreatePendingAdmin();
        var accounts = new FakeAccounts(account);
        var recoveryCodes = new FakeRecoveryCodes();
        var audit = new FakeAudit { ThrowOnAppend = true };
        var transaction = new FakeIdentityTransaction();
        var service = CreateService(accounts, recoveryCodes, audit, transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ConfirmAsync(account.Id, "123456", CancellationToken.None));

        Assert.Equal(1, transaction.ExecuteCalls);
        Assert.Equal(0, transaction.CommitCalls);
        Assert.Equal(1, transaction.RollbackCalls);
        Assert.Equal(10, recoveryCodes.AddedCodes);
        Assert.Equal(1, audit.AppendCalls);
    }

    [Fact]
    public async Task BeginReusesPendingSecretInsteadOfRotatingIt()
    {
        var account = CreatePendingAdmin();
        var accounts = new FakeAccounts(account);
        var service = CreateService(accounts, new FakeRecoveryCodes(), new FakeAudit(), new FakeIdentityTransaction());

        var first = await service.BeginAsync(account.Id, "EduPlatform", CancellationToken.None);
        var second = await service.BeginAsync(account.Id, "EduPlatform", CancellationToken.None);

        Assert.Equal("totp-secret", first.Secret);
        Assert.Equal(first, second);
        Assert.Equal(0, accounts.SaveCalls);
    }

    private static AdminAccount CreatePendingAdmin()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        account.SetPendingTotpSecret("encrypted-secret", Now);
        return account;
    }

    private static AdminMfaEnrollmentService CreateService(
        FakeAccounts accounts,
        FakeRecoveryCodes recoveryCodes,
        FakeAudit audit,
        FakeIdentityTransaction transaction) =>
        new(accounts, recoveryCodes, new FakeTotp(), new FakeRecoveryCodeGenerator(),
            audit, transaction, new FixedTimeProvider(Now));

    private sealed class FakeAccounts(AdminAccount account) : IAdminAccountRepository
    {
        public int SaveCalls { get; private set; }

        public Task<AdminAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(id == account.Id ? account : null);

        public Task<AdminAccount?> GetByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult<AdminAccount?>(normalizedUsername == account.NormalizedUsername ? account : null);

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
        public Task AddAsync(AdminAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }

        public Task<bool> TryConsumeTotpStepAsync(Guid adminAccountId, long timeStep, DateTimeOffset acceptedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FakeRecoveryCodes : IAdminRecoveryCodeRepository
    {
        public int AddedCodes { get; private set; }

        public Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken)
        {
            AddedCodes += recoveryCodes.Count;
            return Task.CompletedTask;
        }

        public Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FakeTotp : IAdminTotpService
    {
        public string GenerateSecret() => "totp-secret";
        public string ProtectSecret(string secret) => "encrypted-secret";
        public string UnprotectSecret(string encryptedSecret) => "totp-secret";
        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now) =>
            secret == "totp-secret" && code == "123456" ? 1234 : null;
        public bool VerifyCode(string secret, string code, DateTimeOffset now) =>
            FindMatchingTimeStep(secret, code, now) is not null;
        public string CreateProvisioningUri(string issuer, string accountName, string secret) =>
            $"otpauth://totp/{issuer}:{accountName}?secret={secret}";
    }

    private sealed class FakeRecoveryCodeGenerator : IAdminRecoveryCodeGenerator
    {
        public IReadOnlyList<string> Generate(int count) =>
            Enumerable.Range(1, count).Select(i => $"RECOVERY-{i:D2}").ToArray();
        public string Hash(string recoveryCode) => $"hash:{recoveryCode}";
    }

    private sealed class FakeAudit : ISecurityAuditRepository
    {
        public bool ThrowOnAppend { get; init; }
        public int AppendCalls { get; private set; }
        public string? LastEventType { get; private set; }

        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            AppendCalls++;
            LastEventType = auditEvent.EventType;
            if (ThrowOnAppend) throw new InvalidOperationException("Simulated audit persistence failure.");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeIdentityTransaction : IAdminIdentityTransaction
    {
        public int ExecuteCalls { get; private set; }
        public int CommitCalls { get; private set; }
        public int RollbackCalls { get; private set; }

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            Func<T, bool> shouldCommit,
            CancellationToken cancellationToken)
        {
            ExecuteCalls++;
            try
            {
                var result = await operation(cancellationToken);
                if (shouldCommit(result)) CommitCalls++;
                else RollbackCalls++;
                return result;
            }
            catch
            {
                RollbackCalls++;
                throw;
            }
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
