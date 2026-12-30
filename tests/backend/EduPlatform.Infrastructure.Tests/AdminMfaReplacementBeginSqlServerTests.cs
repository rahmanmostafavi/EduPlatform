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

public sealed class AdminMfaReplacementBeginSqlServerTests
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
        public string GenerateSecret() => "replacement-secret";
        public string ProtectSecret(string secret) => $"protected:{secret}";
        public string UnprotectSecret(string encryptedSecret) =>
            encryptedSecret == "protected:replacement-secret" ? "replacement-secret" : "old-secret";
        public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now) =>
            secret == "old-secret" && code == "111111" ? 100 :
            secret == "replacement-secret" && code == "222222" ? 101 : null;
        public bool VerifyCode(string secret, string code, DateTimeOffset now) =>
            FindMatchingTimeStep(secret, code, now) is not null;
        public string CreateProvisioningUri(string issuer, string accountName, string secret) =>
            $"otpauth://totp/{issuer}:{accountName}?secret={secret}";
    }

    private sealed class DatabaseFixture : IAsyncDisposable
    {
        public const string Password = "mfa-begin-integration-password";
        public const string RecoveryCode = "BEGIN-RECOVERY-CODE-001";
        public const string SecondRecoveryCode = "BEGIN-RECOVERY-CODE-002";
        public const string RecoveryHandle = "begin-sqlserver-recovery-handle";
        public static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

        private readonly string _databaseName;
        private readonly string _masterConnectionString;
        public DbContextOptions<EduPlatformDbContext> Options { get; }
        public Guid AccountId { get; }
        public Guid? RecoveryCodeId { get; }
        public Guid? SecondRecoveryCodeId { get; }

        private DatabaseFixture(
            string databaseName,
            string masterConnectionString,
            DbContextOptions<EduPlatformDbContext> options,
            Guid accountId,
            Guid? recoveryCodeId,
            Guid? secondRecoveryCodeId)
        {
            _databaseName = databaseName;
            _masterConnectionString = masterConnectionString;
            Options = options;
            AccountId = accountId;
            RecoveryCodeId = recoveryCodeId;
            SecondRecoveryCodeId = secondRecoveryCodeId;
        }

        public static async Task<DatabaseFixture?> CreateAsync(bool seedRecoveryCode, bool seedSecondRecoveryCode = false, bool seedPendingReplacement = false)
        {
            var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
            if (string.IsNullOrWhiteSpace(baseConnectionString)) return null;

            var databaseName = $"EduPlatformMfaBegin_{Guid.NewGuid():N}";
            var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
            await using (var master = new SqlConnection(masterBuilder.ConnectionString))
            {
                await master.OpenAsync();
                await using var command = master.CreateCommand();
                command.CommandText = $"CREATE DATABASE [{databaseName}]";
                await command.ExecuteNonQueryAsync();
            }

            var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
            var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .Options;
            try
            {
                await using (var migrate = new EduPlatformDbContext(options))
                    await migrate.Database.MigrateAsync();

                var hasher = new AdminPasswordHasher();
                var generator = new AdminRecoveryCodeGenerator();
                var account = AdminAccount.Create($"mfabegin-{Guid.NewGuid():N}", hasher.Hash(Password), Now);
                account.SetPendingTotpSecret("old-encrypted", Now);
                account.EnableTotp(Now, 99);
                if (seedPendingReplacement)
                    account.SetPendingTotpReplacement("protected:replacement-secret", Now.AddMinutes(10), Now,
                        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(RecoveryHandle))));
                AdminRecoveryCode? recovery = seedRecoveryCode
                    ? AdminRecoveryCode.Create(account.Id, generator.Hash(RecoveryCode), Now)
                    : null;
                AdminRecoveryCode? secondRecovery = seedSecondRecoveryCode
                    ? AdminRecoveryCode.Create(account.Id, generator.Hash(SecondRecoveryCode), Now)
                    : null;

                await using (var seed = new EduPlatformDbContext(options))
                {
                    seed.AdminAccounts.Add(account);
                    if (recovery is not null) seed.AdminRecoveryCodes.Add(recovery);
                    if (secondRecovery is not null) seed.AdminRecoveryCodes.Add(secondRecovery);
                    await seed.SaveChangesAsync();
                }

                return new DatabaseFixture(databaseName, masterBuilder.ConnectionString, options,
                    account.Id, recovery?.Id, secondRecovery?.Id);
            }
            catch
            {
                await using var master = new SqlConnection(masterBuilder.ConnectionString);
                await master.OpenAsync();
                await using var drop = master.CreateCommand();
                drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
                await drop.ExecuteNonQueryAsync();
                throw;
            }
        }

        public EduPlatformDbContext CreateContext() => new(Options);

        public AdminMfaReplacementService CreateService(EduPlatformDbContext context)
        {
            var accounts = new AdminAccountRepository(context);
            var recoveryCodes = new AdminRecoveryCodeRepository(context);
            var audit = new SecurityAuditRepository(context);
            var transaction = new AdminIdentityTransaction(context);
            var sessions = new AdminSessionRepository(context);
            var passwordHasher = new AdminPasswordHasher();
            var generator = new AdminRecoveryCodeGenerator();
            var time = new FixedTimeProvider(Now);
            var sessionService = new AdminSessionService(accounts, sessions, audit, transaction, time);
            return new AdminMfaReplacementService(accounts, passwordHasher, new TestTotp(),
                recoveryCodes, generator, sessions, sessionService, audit, transaction, time,
                new AdminMfaRecoveryResultRepository(context), CreateRecoveryResultProtector());
        }

        public async ValueTask DisposeAsync()
        {
            await using var master = new SqlConnection(_masterConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task ConcurrentBeginWithSameTotpStepCreatesOnlyOneChallenge()
    {
        await using var database = await DatabaseFixture.CreateAsync(seedRecoveryCode: false);
        if (database is null) return;

        await using var firstContext = database.CreateContext();
        await using var secondContext = database.CreateContext();
        var firstService = database.CreateService(firstContext);
        var secondService = database.CreateService(secondContext);

        async Task<bool> Begin(AdminMfaReplacementService service)
        {
            try
            {
                await service.BeginAsync(database.AccountId, DatabaseFixture.Password, "111111",
                    null, "EduPlatform", CancellationToken.None);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(Begin(firstService), Begin(secondService));
        Assert.Single(results, x => x);
        Assert.Single(results, x => !x);

        await using var verify = database.CreateContext();
        var account = await verify.AdminAccounts.SingleAsync(x => x.Id == database.AccountId);
        Assert.Equal("protected:replacement-secret", account.TotpReplacementSecretEncrypted);
        Assert.Equal(DatabaseFixture.Now.AddMinutes(10), account.TotpReplacementExpiresAt);
        Assert.Equal(100, account.LastTotpAcceptedStep);
    }

    [Fact]
    public async Task ConcurrentConfirmWithDifferentRecoveryCodesCannotCommitTwoReplacements()
    {
        await using var database = await DatabaseFixture.CreateAsync(
            seedRecoveryCode: true, seedSecondRecoveryCode: true, seedPendingReplacement: true);
        if (database is null) return;

        await using var firstContext = database.CreateContext();
        await using var secondContext = database.CreateContext();
        var firstService = database.CreateService(firstContext);
        var secondService = database.CreateService(secondContext);

        async Task<AdminMfaReplacementResult?> Confirm(
            AdminMfaReplacementService service, string recoveryCode)
        {
            try
            {
                return await service.ConfirmAsync(database.AccountId, DatabaseFixture.Password,
                    null, recoveryCode, "222222", "concurrent-confirm-test", DatabaseFixture.RecoveryHandle, CancellationToken.None);
            }
            catch (DbUpdateConcurrencyException)
            {
                return null;
            }
        }

        var results = await Task.WhenAll(
            Confirm(firstService, DatabaseFixture.RecoveryCode),
            Confirm(secondService, DatabaseFixture.SecondRecoveryCode));

        Assert.Single(results, result => result is not null);

        await using var verify = database.CreateContext();
        var account = await verify.AdminAccounts.SingleAsync(x => x.Id == database.AccountId);
        var recoveryCodes = await verify.AdminRecoveryCodes
            .Where(x => x.AdminAccountId == database.AccountId).ToListAsync();
        Assert.Equal("protected:replacement-secret", account.TotpSecretEncrypted);
        Assert.Null(account.TotpReplacementSecretEncrypted);
        Assert.Equal(2, recoveryCodes.Count(code => code.ConsumedAt is not null));
        Assert.Equal(10, recoveryCodes.Count(code => code.ConsumedAt is null));
        Assert.Single(await verify.AdminSessions.Where(x => x.AdminAccountId == database.AccountId).ToListAsync());
        Assert.Equal(1, await verify.SecurityAuditEvents.CountAsync(x =>
            x.AccountId == database.AccountId && x.EventType == "admin.mfa.replaced"));
    }

    [Fact]
    public async Task RecoveryCodeConsumptionRollsBackWhenChallengeAuditFails()
    {
        await using var database = await DatabaseFixture.CreateAsync(seedRecoveryCode: true);
        if (database is null) return;

        await using (var setup = database.CreateContext())
        {
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE OR ALTER TRIGGER [identity].[TR_TestRejectMfaBeginAudit]
                ON [identity].[SecurityAuditEvents]
                AFTER INSERT
                AS
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM inserted
                        WHERE [EventType] = 'admin.mfa.replacement.started')
                    BEGIN
                        THROW 51001, 'Injected MFA begin audit failure.', 1;
                    END
                END
                """);
        }

        await using (var context = database.CreateContext())
        {
            var service = database.CreateService(context);
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.BeginAsync(database.AccountId, DatabaseFixture.Password, null,
                    DatabaseFixture.RecoveryCode, "EduPlatform", CancellationToken.None));
            Assert.IsType<SqlException>(exception.InnerException);
            Assert.Equal(51001, ((SqlException)exception.InnerException!).Number);
        }

        await using var verify = database.CreateContext();
        var account = await verify.AdminAccounts.SingleAsync(x => x.Id == database.AccountId);
        var recoveryCode = await verify.AdminRecoveryCodes.SingleAsync(x => x.Id == database.RecoveryCodeId);
        Assert.Null(account.TotpReplacementSecretEncrypted);
        Assert.Null(account.TotpReplacementExpiresAt);
        Assert.Null(recoveryCode.ConsumedAt);
        Assert.False(await verify.SecurityAuditEvents.AnyAsync(x =>
            x.AccountId == database.AccountId &&
            x.EventType == "admin.mfa.replacement.started"));
    }
}
