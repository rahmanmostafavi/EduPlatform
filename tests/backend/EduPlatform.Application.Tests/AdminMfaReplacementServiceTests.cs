using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class AdminMfaReplacementServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task BeginPersistsEncryptedPendingSecretAndExpiryInsideTransaction()
    {
        var fixture = new Fixture();

        var enrollment = await fixture.Service.BeginAsync(
            fixture.Account.Id, "valid-password", "111111", null, "EduPlatform", CancellationToken.None);

        Assert.Equal("new-secret", enrollment.Secret);
        Assert.Contains("new-secret", enrollment.ProvisioningUri);
        Assert.NotNull(enrollment.RecoveryHandle);
        Assert.Equal(Now.AddMinutes(10), enrollment.ExpiresAt);
        var handleBytes = Convert.FromBase64String(enrollment.RecoveryHandle!.Replace('-', '+').Replace('_', '/') + "=");
        Assert.Equal(32, handleBytes.Length);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(enrollment.RecoveryHandle))),
            fixture.Account.TotpReplacementRecoveryHandleHash);
        Assert.Equal("protected:new-secret", fixture.Account.TotpReplacementSecretEncrypted);
        Assert.Equal(Now.AddMinutes(10), fixture.Account.TotpReplacementExpiresAt);
        Assert.Equal(1, fixture.Accounts.SaveCalls);
        Assert.Equal(1, fixture.Accounts.TotpStepsConsumed);
        Assert.Equal(1, fixture.Accounts.ClearFailedSignInCalls);
        Assert.Contains("admin.mfa.replacement.started", fixture.Audit.Events);
        Assert.Equal(1, fixture.Transaction.Commits);
    }

    [Fact]
    public async Task BeginRejectsMissingExistingFactorAndAuditsFailure()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.BeginAsync(
            fixture.Account.Id, "valid-password", null, null, "EduPlatform", CancellationToken.None));

        Assert.Equal("protected:new-secret", fixture.Account.TotpReplacementSecretEncrypted);
        Assert.Equal(0, fixture.Accounts.SaveCalls);
        Assert.Contains("admin.mfa.replacement.begin.failed", fixture.Audit.Events);
        Assert.Equal(1, fixture.Accounts.FailedSignInCalls);
        Assert.Equal(0, fixture.Transaction.Commits);
    }

    [Fact]
    public async Task BeginRejectsInvalidExistingTotpAndDoesNotCreateChallenge()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.BeginAsync(
            fixture.Account.Id, "valid-password", "000000", null, "EduPlatform", CancellationToken.None));

        Assert.Equal("protected:new-secret", fixture.Account.TotpReplacementSecretEncrypted);
        Assert.Equal(0, fixture.Accounts.TotpStepsConsumed);
        Assert.Contains("admin.mfa.replacement.begin.failed", fixture.Audit.Events);
        Assert.Equal(1, fixture.Accounts.FailedSignInCalls);
    }

    [Fact]
    public async Task BeginCanUseAndConsumeOneRecoveryCodeAsExistingFactorProof()
    {
        var fixture = new Fixture();

        var enrollment = await fixture.Service.BeginAsync(
            fixture.Account.Id, "valid-password", null, "valid-recovery", "EduPlatform", CancellationToken.None);

        Assert.Equal("new-secret", enrollment.Secret);
        Assert.Equal(1, fixture.RecoveryCodes.Consumed);
        Assert.Contains("admin.recovery_code.consumed", fixture.Audit.Events);
        Assert.Contains("admin.mfa.replacement.started", fixture.Audit.Events);
    }

    [Fact]
    public async Task ExpiredPendingChallengeCannotReplaceAuthenticator()
    {
        var fixture = new Fixture();
        fixture.Account.SetPendingTotpReplacement("pending-encrypted", Now.AddSeconds(-1), Now.AddMinutes(-1));

        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Transaction.Calls);
    }

    [Fact]
    public async Task TOTPReplacementRotatesRecoveryCodesRevokesSessionsAndCreatesFreshSessionAtomically()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", "test-device", "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(10, result.RecoveryCodes.Count);
        Assert.Equal("protected:new-secret", fixture.Account.TotpSecretEncrypted);
        Assert.Null(fixture.Account.TotpReplacementSecretEncrypted);
        Assert.Null(fixture.Account.TotpReplacementExpiresAt);
        Assert.Equal(101, fixture.Account.LastTotpAcceptedStep);
        Assert.Equal(1, fixture.RecoveryCodes.Revoked);
        Assert.Equal(10, fixture.RecoveryCodes.Added);
        Assert.Equal(1, fixture.Sessions.Revoked);
        Assert.Equal(1, fixture.Sessions.Created);
        Assert.Equal(1, fixture.Accounts.TotpStepsConsumed);
        Assert.Equal(1, fixture.Accounts.ClearFailedSignInCalls);
        Assert.Contains("admin.mfa.replaced", fixture.Audit.Events);
        Assert.Contains("admin.recovery_codes.rotated", fixture.Audit.Events);
        Assert.Contains("admin.session.created", fixture.Audit.Events);
        Assert.Equal(1, fixture.Transaction.Commits);
        Assert.Equal(1, fixture.Accounts.ClearFailedSignInCalls);
    }

    [Fact]
    public async Task ReplacementRequiresAtomicConsumptionOfTheExistingTotpStep()
    {
        var fixture = new Fixture();
        fixture.Accounts.AllowTotpStepConsumption = false;

        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Sessions.Revoked);
        Assert.Equal(0, fixture.Sessions.Created);
        Assert.Equal(1, fixture.Accounts.TotpStepsConsumed);
        Assert.Equal(1, fixture.Accounts.FailedSignInCalls);
        Assert.Equal(0, fixture.Transaction.Commits);
    }

    [Fact]
    public async Task RecoveryCodeCanAuthorizeReplacementWhenAuthenticatorIsLost()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", null, "valid-recovery",
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, fixture.RecoveryCodes.Consumed);
        Assert.Contains("admin.recovery_code.consumed", fixture.Audit.Events);
        Assert.Equal(1, fixture.RecoveryCodes.Revoked);
        Assert.Equal(10, result.RecoveryCodes.Count);
        Assert.Equal("protected:new-secret", fixture.Account.TotpSecretEncrypted);
    }

    [Fact]
    public async Task SuccessfulReplacementChallengeCannotBeConfirmedAgain()
    {
        var fixture = new Fixture();
        var first = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", null, "valid-recovery",
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(first);
        Assert.Equal(1, fixture.RecoveryCodes.Consumed);
        var transactionCallsAfterSuccess = fixture.Transaction.Calls;

        var replay = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", null, "valid-recovery",
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(replay);
        Assert.Equal(1, fixture.RecoveryCodes.Consumed);
        Assert.Equal(transactionCallsAfterSuccess, fixture.Transaction.Calls);
        Assert.Null(fixture.Account.TotpReplacementSecretEncrypted);
        Assert.Equal(1, fixture.Sessions.Created);
    }

    [Fact]
    public async Task InvalidOldFactorDoesNotChangeMfaOrRevokeSessions()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "000000", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.RecoveryCodes.Revoked);
        Assert.Equal(0, fixture.Sessions.Revoked);
        Assert.Equal(0, fixture.Transaction.Commits);
        Assert.Equal(1, fixture.Accounts.FailedSignInCalls);
    }

    [Fact]
    public async Task PreviouslyAcceptedTotpStepCannotAuthorizeReplacementAgain()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "333333", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Transaction.Calls);
    }

    [Fact]
    public async Task NewAuthenticatorProofCannotBeOlderThanCurrentAuthenticatorProof()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "555555", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Transaction.Calls);
    }

    [Fact]
    public async Task NewAuthenticatorCodeCannotMoveAcceptedStepBackwards()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "444444", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Transaction.Calls);
    }

    [Fact]
    public async Task ReplacementRequiresExactlyOneExistingFactor()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", "valid-recovery",
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("old-encrypted", fixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, fixture.Transaction.Calls);
    }

    [Fact]
    public async Task ConfirmationRejectsMissingOrMismatchedRecoveryHandle()
    {
        var missingFixture = new Fixture();
        var missing = await missingFixture.Service.ConfirmAsync(
            missingFixture.Account.Id, "valid-password", "111111", null,
            "222222", null, null, CancellationToken.None);
        Assert.Null(missing);
        Assert.Equal("old-encrypted", missingFixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, missingFixture.Transaction.Calls);

        var mismatchFixture = new Fixture();
        var mismatch = await mismatchFixture.Service.ConfirmAsync(
            mismatchFixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "attacker-controlled-handle", CancellationToken.None);
        Assert.Null(mismatch);
        Assert.Equal("old-encrypted", mismatchFixture.Account.TotpSecretEncrypted);
        Assert.Equal(0, mismatchFixture.Transaction.Calls);
    }

    [Fact]
    public async Task RecoveryResultCanBeRetrievedWithMatchingHandleWithinExpiry()
    {
        var fixture = new Fixture();
        var result = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotNull(fixture.RecoveryResults.Stored);
        var payload = await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None);
        Assert.NotNull(payload);
        Assert.Equal(result.Session.SessionId, payload.SessionId);
        Assert.Equal(result.Session.RefreshToken, payload.RefreshToken);
        Assert.Equal(result.RecoveryCodes, payload.RecoveryCodes);
        Assert.Contains("admin.mfa.recovery_result.retrieved", fixture.Audit.Events);
    }

    [Fact]
    public async Task RecoveryResultCanBeRetrievedRepeatedlyWithoutRotatingCredentialsOrMutatingTheStoredResult()
    {
        var fixture = new Fixture();
        var confirmation = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(confirmation);
        var storedResult = fixture.RecoveryResults.Stored;
        Assert.NotNull(storedResult);

        var first = await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None);
        var second = await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first.SessionId, second.SessionId);
        Assert.Equal(first.AdminAccountId, second.AdminAccountId);
        Assert.Equal(first.RefreshToken, second.RefreshToken);
        Assert.Equal(first.RefreshTokenExpiresAt, second.RefreshTokenExpiresAt);
        Assert.Equal(first.RecoveryCodes, second.RecoveryCodes);
        Assert.Same(storedResult, fixture.RecoveryResults.Stored);
        Assert.Equal(1, fixture.Sessions.Created);
        Assert.Equal(2, fixture.Audit.Events.Count(x => x == "admin.mfa.recovery_result.retrieved"));
    }

    [Fact]
    public async Task RecoveryResultRetrievalRejectsCredentialsAfterTheSessionRefreshTokenIsRotated()
    {
        var fixture = new Fixture();
        var confirmation = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(confirmation);
        var previousHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(confirmation!.Session.RefreshToken)));
        var replacementHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("rotated-refresh-token")));
        fixture.Sessions.LastAdded!.RotateRefreshToken(
            previousHash, replacementHash, Now.AddMinutes(1), TimeSpan.FromDays(30));

        var payload = await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None);

        Assert.Null(payload);
        Assert.Contains("admin.mfa.recovery_result.retrieval.denied", fixture.Audit.Events);
    }

    [Fact]
    public async Task RecoveryResultRetrievalRejectsCredentialsAfterTheAdministratorIsSuspended()
    {
        var fixture = new Fixture();
        var confirmation = await fixture.Service.ConfirmAsync(
            fixture.Account.Id, "valid-password", "111111", null,
            "222222", null, "test-recovery-handle", CancellationToken.None);

        Assert.NotNull(confirmation);
        fixture.Account.Suspend(Now.AddMinutes(1));

        var payload = await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None);

        Assert.Null(payload);
        Assert.Contains("admin.mfa.recovery_result.retrieval.denied", fixture.Audit.Events);
    }

    [Fact]
    public async Task RecoveryResultRetrievalRejectsExpiredOrUnknownHandle()
    {
        var fixture = new Fixture();
        var resultId = Guid.NewGuid();
        var handleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("test-recovery-handle")));
        var plaintext = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new AdminMfaRecoveryResultPayload(Guid.NewGuid(), fixture.Account.Id, "refresh", Now.AddMinutes(2), ["code"]));
        var encrypted = fixture.RecoveryResultProtector.Encrypt(resultId, fixture.Account.Id, Now.AddMinutes(-1), plaintext);
        fixture.RecoveryResults.Stored = AdminMfaRecoveryResult.Create(
            resultId, fixture.Account.Id, handleHash, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag,
            fixture.RecoveryResultProtector.KeyId, Now.AddMinutes(-6), Now.AddMinutes(-1));

        Assert.Null(await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None));
        Assert.Contains("admin.mfa.recovery_result.retrieval.denied", fixture.Audit.Events);
        Assert.Null(await fixture.Service.RetrieveRecoveryResultAsync("unknown-handle", CancellationToken.None));
    }

    [Fact]
    public async Task RecoveryResultRetrievalRejectsKeyIdMismatch()
    {
        var fixture = new Fixture();
        var resultId = Guid.NewGuid();
        var handleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("test-recovery-handle")));
        var encrypted = fixture.RecoveryResultProtector.Encrypt(resultId, fixture.Account.Id, Now.AddMinutes(5), [1, 2, 3]);
        fixture.RecoveryResults.Stored = AdminMfaRecoveryResult.Create(
            resultId, fixture.Account.Id, handleHash, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag,
            "retired-key-id", Now, Now.AddMinutes(5));

        Assert.Null(await fixture.Service.RetrieveRecoveryResultAsync("test-recovery-handle", CancellationToken.None));
        Assert.Contains("admin.mfa.recovery_result.retrieval.denied", fixture.Audit.Events);
    }

    [Fact]
    public async Task RecoveryResultRetrievalRejectsPayloadWithWrongRecoveryCodeCount()
    {
        var fixture = new Fixture();
        var resultId = Guid.NewGuid();
        const string handle = "test-recovery-handle";
        var handleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(handle)));
        var plaintext = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new AdminMfaRecoveryResultPayload(
                Guid.NewGuid(), fixture.Account.Id, "refresh", Now.AddMinutes(2),
                Enumerable.Range(1, 9).Select(i => $"CODE-{i:D2}").ToArray()));
        var expiresAt = Now.AddMinutes(5);
        var encrypted = fixture.RecoveryResultProtector.Encrypt(
            resultId, fixture.Account.Id, expiresAt, plaintext);
        fixture.RecoveryResults.Stored = AdminMfaRecoveryResult.Create(
            resultId, fixture.Account.Id, handleHash, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag,
            fixture.RecoveryResultProtector.KeyId, Now, expiresAt);

        var payload = await fixture.Service.RetrieveRecoveryResultAsync(handle, CancellationToken.None);

        Assert.Null(payload);
        Assert.Contains("admin.mfa.recovery_result.retrieval.denied", fixture.Audit.Events);
    }

    private sealed class Fixture
    {
        public AdminAccount Account { get; } = CreateActiveAdmin();
        public FakeAccounts Accounts { get; }
        public FakeRecoveryCodes RecoveryCodes { get; } = new();
        public FakeSessions Sessions { get; } = new();
        public FakeAudit Audit { get; } = new();
        public FakeTransaction Transaction { get; } = new();
        public FakeRecoveryResultRepository RecoveryResults { get; } = new();
        public FakeRecoveryResultProtector RecoveryResultProtector { get; } = new();
        public AdminMfaReplacementService Service { get; }

        public Fixture()
        {
            Accounts = new FakeAccounts(Account);
            var totp = new FakeTotp();
            var generator = new FakeRecoveryCodeGenerator();
            var sessionService = new AdminSessionService(Accounts, Sessions, Audit, Transaction, new FixedTimeProvider(Now));
            Service = new AdminMfaReplacementService(Accounts, new FakePasswordHasher(), totp,
                RecoveryCodes, generator, Sessions, sessionService, Audit, Transaction, new FixedTimeProvider(Now), RecoveryResults, RecoveryResultProtector);
        }
    }

    private static AdminAccount CreateActiveAdmin()
    {
        var account = AdminAccount.Create("admin", "password-hash", Now);
        account.SetPendingTotpSecret("old-encrypted", Now);
        account.EnableTotp(Now, 99);
        account.SetPendingTotpReplacement("protected:new-secret", Now.AddMinutes(10), Now,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("test-recovery-handle"))));
        return account;
    }

    private sealed class FakeAccounts(AdminAccount account) : IAdminAccountRepository
    {
        public int SaveCalls { get; private set; }
        public int TotpStepsConsumed { get; private set; }
        public int FailedSignInCalls { get; private set; }
        public int ClearFailedSignInCalls { get; private set; }
        public bool AllowTotpStepConsumption { get; set; } = true;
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
            Task.FromResult(++TotpStepsConsumed == 1 && AllowTotpStepConsumption && timeStep == 100);
        public Task RegisterFailedSignInAsync(Guid adminAccountId, DateTimeOffset failedAt, CancellationToken cancellationToken)
        {
            FailedSignInCalls++;
            return Task.CompletedTask;
        }
        public Task ClearFailedSignInAttemptsAsync(Guid adminAccountId, DateTimeOffset succeededAt, CancellationToken cancellationToken)
        {
            ClearFailedSignInCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRecoveryCodes : IAdminRecoveryCodeRepository
    {
        public int Consumed { get; private set; }
        public int Revoked { get; private set; }
        public int Added { get; private set; }
        public Task AddRangeAsync(IReadOnlyCollection<AdminRecoveryCode> recoveryCodes, CancellationToken cancellationToken)
        {
            Added += recoveryCodes.Count;
            return Task.CompletedTask;
        }
        public Task<bool> TryConsumeAsync(Guid adminAccountId, string codeHash, DateTimeOffset consumedAt, CancellationToken cancellationToken)
        {
            if (codeHash != "hash:valid-recovery") return Task.FromResult(false);
            Consumed++;
            return Task.FromResult(true);
        }
        public Task<int> RevokeAllUnconsumedAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            Revoked++;
            return Task.FromResult(Revoked);
        }
    }

    private sealed class FakeSessions : IAdminSessionRepository
    {
        public int Created { get; private set; }
        public int Revoked { get; private set; }
        public AdminSession? LastAdded { get; private set; }
        public Task<bool> AddWithinDeviceLimitAsync(AdminSession session, int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            Created++;
            LastAdded = session;
            return Task.FromResult(true);
        }
        public Task<IReadOnlyList<AdminSessionSummary>> GetActiveSessionsAsync(Guid adminAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminSessionSummary>>([]);

        public Task<AdminSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<AdminSession?>(LastAdded is not null && LastAdded.RefreshTokenHash == refreshTokenHash ? LastAdded : null);
        public Task RevokeAsync(Guid sessionId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> RevokeAllActiveAsync(Guid adminAccountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
        {
            Revoked++;
            return Task.FromResult(Revoked);
        }
        public Task<bool> RotateWithHistoryAsync(AdminSession session, ConsumedAdminRefreshToken consumedToken, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<ConsumedAdminRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<ConsumedAdminRefreshToken?>(null);
        public Task RevokeTokenFamilyAsync(Guid tokenFamilyId, DateTimeOffset revokedAt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakePasswordHasher : IAdminPasswordHasher
    {
        public string Hash(string password) => "password-hash";
        public bool Verify(string password, string passwordHash) => password == "valid-password" && passwordHash == "password-hash";
    }

    private sealed class FakeTotp : IAdminTotpService
    {
        public string GenerateSecret() => "new-secret";
        public string ProtectSecret(string secret) => $"protected:{secret}";
        public string UnprotectSecret(string encryptedSecret) => encryptedSecret == "old-encrypted" ? "old-secret" : encryptedSecret == "protected:new-secret" ? "new-secret" : encryptedSecret;
        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now) =>
            (secret == "old-secret" && code == "111111") ? 100 :
            (secret == "old-secret" && code == "333333") ? 99 :
            (secret == "old-secret" && code == "555555") ? 102 :
            (secret == "new-secret" && code == "222222") ? 101 :
            (secret == "new-secret" && code == "444444") ? 99 : null;
        public bool VerifyCode(string secret, string code, DateTimeOffset now) => FindMatchingTimeStep(secret, code, now) is not null;
        public string CreateProvisioningUri(string issuer, string accountName, string secret) => $"otpauth://totp/{issuer}:{accountName}?secret={secret}";
    }

    private sealed class FakeRecoveryCodeGenerator : IAdminRecoveryCodeGenerator
    {
        public IReadOnlyList<string> Generate(int count) => Enumerable.Range(1, count).Select(i => $"NEW-{i:D2}").ToArray();
        public string Hash(string recoveryCode) => $"hash:{recoveryCode}";
    }

    private sealed class FakeAudit : ISecurityAuditRepository
    {
        public List<string> Events { get; } = [];
        public Task AppendAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent.EventType);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTransaction : IAdminIdentityTransaction
    {
        public int Calls { get; private set; }
        public int Commits { get; private set; }
        private bool _insideTransaction;

        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken cancellationToken)
        {
            Calls++;
            if (_insideTransaction) return await operation(cancellationToken);

            _insideTransaction = true;
            try
            {
                var result = await operation(cancellationToken);
                if (shouldCommit(result)) Commits++;
                return result;
            }
            finally
            {
                _insideTransaction = false;
            }
        }
    }

    private sealed class FakeRecoveryResultRepository : IAdminMfaRecoveryResultRepository
    {
        public AdminMfaRecoveryResult? Stored { get; set; }
        public Task AddAsync(AdminMfaRecoveryResult result, CancellationToken cancellationToken)
        {
            Stored = result;
            return Task.CompletedTask;
        }
        public Task<AdminMfaRecoveryResult?> GetByHandleHashAsync(string handleHash, CancellationToken cancellationToken) =>
            Task.FromResult<AdminMfaRecoveryResult?>(Stored is not null && Stored.HandleHash == handleHash ? Stored : null);
        public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class FakeRecoveryResultProtector : IAdminMfaRecoveryResultProtector
    {
        public string KeyId => "test-key-v1";
        public (byte[] Ciphertext, byte[] Nonce, byte[] Tag) Encrypt(
            Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt, ReadOnlySpan<byte> plaintext) =>
            (Encoding.UTF8.GetBytes(Convert.ToBase64String(plaintext)), new byte[12], new byte[16]);
        public byte[] Decrypt(
            string keyId, Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt,
            ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag) =>
            Convert.FromBase64String(Encoding.UTF8.GetString(ciphertext));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
