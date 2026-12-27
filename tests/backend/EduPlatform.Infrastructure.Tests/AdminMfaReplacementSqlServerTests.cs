using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminMfaReplacementSqlServerTests
{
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
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now);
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
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    replacement.ConfirmAsync(account.Id, password, null, recoveryCode,
                        "222222", "replacement-device", CancellationToken.None));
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
            account.SetPendingTotpReplacement("protected:new-secret", now.AddMinutes(10), now);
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
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectReplacementSession]
                    ON [identity].[AdminSessions]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (SELECT 1 FROM inserted)
                            THROW 51001, 'Injected replacement session creation failure.', 1;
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
                    recoveryGenerator, sessions, sessionService, audit, transaction, new FixedTimeProvider(now));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    replacement.ConfirmAsync(account.Id, password, null, recoveryCode,
                        "222222", "replacement-device", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51001, ((SqlException)exception.InnerException!).Number);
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

}
