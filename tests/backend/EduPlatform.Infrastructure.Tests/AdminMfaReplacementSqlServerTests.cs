using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminMfaReplacementSqlServerTests
{
    private static AdminMfaRecoveryResultProtector CreateRecoveryResultProtector() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "test-key-v1",
            ["AdminSecurity:MfaRecoveryResultEncryption:Keys:test-key-v1"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build());

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestTotp : IAdminTotpService
    {
        public string GenerateSecret() => "new-secret";
        public string ProtectSecret(string secret) => $"protected:{secret}";
        public string UnprotectSecret(string encryptedSecret) => encryptedSecret == "protected:new-secret" ? "new-secret" : "old-secret";
        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now) =>
            secret == "new-secret" && code == "222222" ? 101 : null;
        public bool VerifyCode(string secret, string code, DateTimeOffset now) =>
            FindMatchingTimeStep(secret, code, now) is not null;
        public string CreateProvisioningUri(string issuer, string accountName, string secret) =>
            $"otpauth://totp/{issuer}:{accountName}?secret={secret}";
    }

    [Fact]
    public async Task SuccessfulReplacementPersistsEncryptedResultThatCanBeRecoveredOnSqlServer()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformMfaResultSuccess_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
            const string password = "mfa-success-integration-password";
            const string oldRecoveryCode = "OLD-RECOVERY-CODE-SUCCESS-001";
            const string recoveryHandle = "sqlserver-success-recovery-handle";
            var passwordHasher = new AdminPasswordHasher();
            var recoveryGenerator = new AdminRecoveryCodeGenerator();
            var account = AdminAccount.Create($"mfasuccess-{Guid.NewGuid():N}", passwordHasher.Hash(password), now);
            account.SetPendingTotpSecret("old-encrypted", now);
            account.EnableTotp(now, 100);
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recoveryHandle))));
            var oldRecoveryEntity = AdminRecoveryCode.Create(account.Id, recoveryGenerator.Hash(oldRecoveryCode), now);

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                seed.AdminRecoveryCodes.Add(oldRecoveryEntity);
                await seed.SaveChangesAsync();
            }

            var protector = CreateRecoveryResultProtector();
            await using (var context = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var sessionService = new AdminSessionService(accounts, sessions, audit, transaction, new FixedTimeProvider(now));
                var replacement = new AdminMfaReplacementService(
                    accounts, passwordHasher, new TestTotp(), new AdminRecoveryCodeRepository(context),
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now),
                    new AdminMfaRecoveryResultRepository(context), protector);

                var confirmed = await replacement.ConfirmAsync(
                    account.Id, password, null, oldRecoveryCode, "222222",
                    "replacement-device", recoveryHandle, CancellationToken.None);

                Assert.NotNull(confirmed);
                Assert.Equal(10, confirmed.RecoveryCodes.Count);
                var recovered = await replacement.RetrieveRecoveryResultAsync(recoveryHandle, CancellationToken.None);
                Assert.NotNull(recovered);
                Assert.Equal(confirmed.Session.SessionId, recovered.SessionId);
                Assert.Equal(confirmed.Session.AdminAccountId, recovered.AdminAccountId);
                Assert.Equal(confirmed.Session.RefreshToken, recovered.RefreshToken);
                Assert.Equal(confirmed.Session.ExpiresAt, recovered.RefreshTokenExpiresAt);
                Assert.Equal(confirmed.RecoveryCodes, recovered.RecoveryCodes);
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var stored = await verify.Set<AdminMfaRecoveryResult>().SingleAsync(x => x.AdminAccountId == account.Id);
                Assert.Equal(protector.KeyId, stored.KeyId);
                Assert.NotEmpty(stored.Ciphertext);
                Assert.Equal(12, stored.Nonce.Length);
                Assert.Equal(16, stored.Tag.Length);
                Assert.Equal(now.AddMinutes(5), stored.ExpiresAt);
                Assert.Equal(1, await verify.Set<AdminMfaRecoveryResult>().CountAsync(x => x.AdminAccountId == account.Id));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task AuditFailureRollsBackMfaReplacementRecoveryRotationAndSessionRevocation()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformMfaReplace_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
            const string password = "mfa-replacement-integration-password";
            const string recoveryCode = "OLD-RECOVERY-CODE-001";
            const string refreshToken = "integration-refresh-token";
            var passwordHasher = new AdminPasswordHasher();
            var recoveryGenerator = new AdminRecoveryCodeGenerator();
            var account = AdminAccount.Create($"mfareplace-{Guid.NewGuid():N}", passwordHasher.Hash(password), now);
            account.SetPendingTotpSecret("old-encrypted", now);
            account.EnableTotp(now, 100);
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sqlserver-test-handle"))));
            var recoveryEntity = AdminRecoveryCode.Create(account.Id, recoveryGenerator.Hash(recoveryCode), now);
            var refreshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
            var session = AdminSession.Create(account.Id, refreshHash, now, now.AddDays(30), "sqlserver-test");

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                seed.AdminRecoveryCodes.Add(recoveryEntity);
                seed.AdminSessions.Add(session);
                await seed.SaveChangesAsync();
                await seed.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectMfaReplacementAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] = 'admin.recovery_codes.rotated')
                        BEGIN
                            THROW 51000, 'Injected MFA replacement audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var sessionService = new AdminSessionService(accounts, sessions, audit, transaction, new FixedTimeProvider(now));
                var replacement = new AdminMfaReplacementService(
                    accounts, passwordHasher, new TestTotp(), new AdminRecoveryCodeRepository(context),
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now),
                    new AdminMfaRecoveryResultRepository(context), CreateRecoveryResultProtector());

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    replacement.ConfirmAsync(account.Id, password, null, recoveryCode,
                        "222222", "replacement-device", "sqlserver-test-handle", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verify.AdminAccounts.SingleAsync(x => x.Id == account.Id);
                var persistedCode = await verify.AdminRecoveryCodes.SingleAsync(x => x.Id == recoveryEntity.Id);
                var persistedSession = await verify.AdminSessions.SingleAsync(x => x.Id == session.Id);

                Assert.Equal("old-encrypted", persistedAccount.TotpSecretEncrypted);
                Assert.Equal("protected:new-secret", persistedAccount.TotpReplacementSecretEncrypted);
                Assert.Equal(now.AddMinutes(10), persistedAccount.TotpReplacementExpiresAt);
                Assert.Null(persistedCode.ConsumedAt);
                Assert.Equal(1, await verify.AdminRecoveryCodes.CountAsync(x => x.AdminAccountId == account.Id));
                Assert.Null(persistedSession.RevokedAt);
                Assert.False(await verify.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == account.Id &&
                    (x.EventType == "admin.mfa.replaced" || x.EventType == "admin.recovery_codes.rotated")));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task SessionCreationFailureRollsBackMfaReplacementRecoveryRotationAndPriorSessionRevocation()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformMfaSessionFail_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
            const string password = "mfa-session-failure-integration-password";
            const string recoveryCode = "OLD-RECOVERY-CODE-SESSION-001";
            const string refreshToken = "session-failure-integration-refresh-token";
            var passwordHasher = new AdminPasswordHasher();
            var recoveryGenerator = new AdminRecoveryCodeGenerator();
            var account = AdminAccount.Create($"mfasessionfail-{Guid.NewGuid():N}", passwordHasher.Hash(password), now);
            account.SetPendingTotpSecret("old-encrypted", now);
            account.EnableTotp(now, 100);
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sqlserver-test-handle"))));
            var recoveryEntity = AdminRecoveryCode.Create(account.Id, recoveryGenerator.Hash(recoveryCode), now);
            var refreshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
            var session = AdminSession.Create(account.Id, refreshHash, now, now.AddDays(30), "sqlserver-test");

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                seed.AdminRecoveryCodes.Add(recoveryEntity);
                seed.AdminSessions.Add(session);
                await seed.SaveChangesAsync();
                await seed.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE [identity].[AdminSessions] WITH NOCHECK
                    ADD CONSTRAINT [CK_TestRejectReplacementSession]
                    CHECK ([DeviceLabel] <> 'replacement-device')
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var sessionService = new AdminSessionService(accounts, sessions, audit, transaction, new FixedTimeProvider(now));
                var replacement = new AdminMfaReplacementService(
                    accounts, passwordHasher, new TestTotp(), new AdminRecoveryCodeRepository(context),
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now),
                    new AdminMfaRecoveryResultRepository(context), CreateRecoveryResultProtector());

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    replacement.ConfirmAsync(account.Id, password, null, recoveryCode,
                        "222222", "replacement-device", "sqlserver-test-handle", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(547, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verify.AdminAccounts.SingleAsync(x => x.Id == account.Id);
                var persistedCode = await verify.AdminRecoveryCodes.SingleAsync(x => x.Id == recoveryEntity.Id);
                var persistedSession = await verify.AdminSessions.SingleAsync(x => x.Id == session.Id);

                Assert.Equal("old-encrypted", persistedAccount.TotpSecretEncrypted);
                Assert.Equal("protected:new-secret", persistedAccount.TotpReplacementSecretEncrypted);
                Assert.Equal(now.AddMinutes(10), persistedAccount.TotpReplacementExpiresAt);
                Assert.Null(persistedCode.ConsumedAt);
                Assert.Equal(1, await verify.AdminRecoveryCodes.CountAsync(x => x.AdminAccountId == account.Id));
                Assert.Null(persistedSession.RevokedAt);
                Assert.Equal(1, await verify.AdminSessions.CountAsync(x => x.AdminAccountId == account.Id));
                Assert.False(await verify.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == account.Id &&
                    (x.EventType == "admin.mfa.replaced" ||
                     x.EventType == "admin.recovery_codes.rotated" ||
                     x.EventType == "admin.session.created")));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }


    [Fact]
    public async Task ConcurrentConfirmationsUsingTheSameRecoveryCodeAllowExactlyOneReplacement()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformMfaConcurrent_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
            const string password = "mfa-concurrent-integration-password";
            const string recoveryCode = "OLD-RECOVERY-CODE-CONCURRENT-001";
            const string refreshToken = "concurrent-integration-refresh-token";
            var passwordHasher = new AdminPasswordHasher();
            var recoveryGenerator = new AdminRecoveryCodeGenerator();
            var account = AdminAccount.Create($"mfaconcurrent-{Guid.NewGuid():N}", passwordHasher.Hash(password), now);
            account.SetPendingTotpSecret("old-encrypted", now);
            account.EnableTotp(now, 100);
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sqlserver-test-handle"))));
            var recoveryEntity = AdminRecoveryCode.Create(account.Id, recoveryGenerator.Hash(recoveryCode), now);
            var refreshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
            var priorSession = AdminSession.Create(account.Id, refreshHash, now, now.AddDays(30), "prior-device");

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                seed.AdminRecoveryCodes.Add(recoveryEntity);
                seed.AdminSessions.Add(priorSession);
                await seed.SaveChangesAsync();
            }

            var coordinatingTotp = new CoordinatingTotp();
            async Task<AdminMfaReplacementResult?> ConfirmWithIndependentContextAsync()
            {
                await using var context = new EduPlatformDbContext(options);
                var accounts = new AdminAccountRepository(context);
                var sessions = new AdminSessionRepository(context);
                var audit = new SecurityAuditRepository(context);
                var transaction = new AdminIdentityTransaction(context);
                var sessionService = new AdminSessionService(
                    accounts, sessions, audit, transaction, new FixedTimeProvider(now));
                var replacement = new AdminMfaReplacementService(
                    accounts, passwordHasher, coordinatingTotp, new AdminRecoveryCodeRepository(context),
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now),
                    new AdminMfaRecoveryResultRepository(context), CreateRecoveryResultProtector());

                return await replacement.ConfirmAsync(
                    account.Id, password, null, recoveryCode, "222222", "replacement-device", "sqlserver-test-handle", CancellationToken.None);
            }

            var first = Task.Run(ConfirmWithIndependentContextAsync);
            var second = Task.Run(ConfirmWithIndependentContextAsync);
            Assert.True(coordinatingTotp.WaitForBoth(TimeSpan.FromSeconds(20)),
                "Both requests must load and validate the same pending challenge before either enters the transaction.");
            coordinatingTotp.Release();

            var results = await Task.WhenAll(first, second);
            Assert.Equal(1, results.Count(result => result is not null));
            Assert.Equal(1, results.Count(result => result is null));
            var successful = Assert.Single(results.Where(result => result is not null))!;

            Assert.Equal(10, successful.RecoveryCodes.Count);
            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verify.AdminAccounts.SingleAsync(x => x.Id == account.Id);
                var persistedPriorSession = await verify.AdminSessions.SingleAsync(x => x.Id == priorSession.Id);
                var sessions = await verify.AdminSessions.Where(x => x.AdminAccountId == account.Id).ToListAsync();
                var recoveryCodes = await verify.AdminRecoveryCodes.Where(x => x.AdminAccountId == account.Id).ToListAsync();
                var auditEvents = await verify.SecurityAuditEvents.Where(x => x.AccountId == account.Id).ToListAsync();

                Assert.Equal("protected:new-secret", persistedAccount.TotpSecretEncrypted);
                Assert.Null(persistedAccount.TotpReplacementSecretEncrypted);
                Assert.NotNull(persistedPriorSession.RevokedAt);
                Assert.Equal(2, sessions.Count);
                Assert.Single(sessions.Where(x => x.RevokedAt == null));
                Assert.Equal(1, recoveryCodes.Count(x => x.Id == recoveryEntity.Id && x.ConsumedAt != null));
                Assert.Equal(10, recoveryCodes.Count(x => x.ConsumedAt == null));
                Assert.Equal(1, auditEvents.Count(x => x.EventType == "admin.mfa.replaced"));
                Assert.Equal(1, auditEvents.Count(x => x.EventType == "admin.recovery_codes.rotated"));
                Assert.Equal(1, auditEvents.Count(x => x.EventType == "admin.session.created"));
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed class CoordinatingTotp : IAdminTotpService
    {
        private readonly CountdownEvent bothRequests = new(2);
        private readonly ManualResetEventSlim release = new(false);

        public string GenerateSecret() => "new-secret";
        public string ProtectSecret(string secret) => $"protected:{secret}";
        public string UnprotectSecret(string encryptedSecret) =>
            encryptedSecret == "protected:new-secret" ? "new-secret" : "old-secret";

        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now)
        {
            if (secret != "new-secret" || code != "222222") return null;
            bothRequests.Signal();
            if (!release.Wait(TimeSpan.FromSeconds(30)))
                throw new TimeoutException("Concurrent MFA requests were not released.");
            return 101;
        }

        public bool VerifyCode(string secret, string code, DateTimeOffset now) =>
            FindMatchingTimeStep(secret, code, now) is not null;

        public string CreateProvisioningUri(string issuer, string accountName, string secret) =>
            $"otpauth://totp/{issuer}:{accountName}?secret={secret}";

        public bool WaitForBoth(TimeSpan timeout) => bothRequests.Wait(timeout);
        public void Release() => release.Set();
    }

}
