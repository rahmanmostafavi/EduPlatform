using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminMfaRecoveryResultRetrievalSqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("expired")]
    [InlineData("revoked-session")]
    [InlineData("suspended-account")]
    public async Task RetrievalEnforcesExpiryAndCurrentAccountAndSessionState(string scenario)
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformMfaRetrieve_{Guid.NewGuid():N}";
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
            var createdAt = now.AddMinutes(-2);
            const string handle = "sqlserver-recovery-handle-for-repeat-retrieval";
            const string refreshToken = "sqlserver-recovery-refresh-token";
            var expiresAt = scenario == "expired" ? now.AddMinutes(-1) : now.AddMinutes(5);
            var account = AdminAccount.Create(
                $"mfaretrieve-{Guid.NewGuid():N}", new AdminPasswordHasher().Hash("retrieval-test-password"), createdAt);
            account.SetPendingTotpSecret("encrypted-totp-secret", createdAt);
            account.EnableTotp(createdAt, 100);
            if (scenario == "suspended-account")
                account.Suspend(now.AddMinutes(-1));

            var refreshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
            var session = AdminSession.Create(account.Id, refreshHash, createdAt, now.AddDays(30), "recovery-test-device");
            if (scenario == "revoked-session")
                session.Revoke(now.AddMinutes(-1));

            var resultId = Guid.NewGuid();
            var recoveryCodes = Enumerable.Range(1, 10).Select(index => $"RECOVERY-CODE-{index:000}").ToArray();
            var payload = JsonSerializer.SerializeToUtf8Bytes(new AdminMfaRecoveryResultPayload(
                session.Id, account.Id, refreshToken, session.RefreshTokenExpiresAt, recoveryCodes));
            var protector = new AdminMfaRecoveryResultProtector(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "sqlserver-test-key",
                    ["AdminSecurity:MfaRecoveryResultEncryption:Keys:sqlserver-test-key"] =
                        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                }).Build());
            var encrypted = protector.Encrypt(resultId, account.Id, expiresAt, payload);
            var handleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(handle)));
            var storedResult = AdminMfaRecoveryResult.Create(
                resultId, account.Id, handleHash, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag,
                protector.KeyId, createdAt, expiresAt);

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                seed.AdminSessions.Add(session);
                seed.Set<AdminMfaRecoveryResult>().Add(storedResult);
                await seed.SaveChangesAsync();
            }

            AdminMfaRecoveryResult before;
            await using (var verify = new EduPlatformDbContext(options))
                before = await verify.Set<AdminMfaRecoveryResult>().AsNoTracking().SingleAsync(x => x.Id == resultId);

            await using (var context = new EduPlatformDbContext(options))
            {
                var service = new AdminMfaReplacementService(
                    new AdminAccountRepository(context),
                    null!,
                    null!,
                    null!,
                    null!,
                    new AdminSessionRepository(context),
                    null!,
                    new SecurityAuditRepository(context),
                    null!,
                    new FixedTimeProvider(now),
                    new AdminMfaRecoveryResultRepository(context),
                    protector);

                var first = await service.RetrieveRecoveryResultAsync(handle, CancellationToken.None);
                var second = await service.RetrieveRecoveryResultAsync(handle, CancellationToken.None);

                if (scenario == "valid")
                {
                    Assert.NotNull(first);
                    Assert.NotNull(second);
                    Assert.Equal(first.SessionId, second.SessionId);
                    Assert.Equal(first.AdminAccountId, second.AdminAccountId);
                    Assert.Equal(first.RefreshToken, second.RefreshToken);
                    Assert.Equal(first.RefreshTokenExpiresAt, second.RefreshTokenExpiresAt);
                    Assert.Equal(first.RecoveryCodes, second.RecoveryCodes);
                    Assert.Equal(session.Id, first.SessionId);
                    Assert.Equal(account.Id, first.AdminAccountId);
                    Assert.Equal(refreshToken, first.RefreshToken);
                    Assert.Equal(recoveryCodes, first.RecoveryCodes);
                }
                else
                {
                    Assert.Null(first);
                    Assert.Null(second);
                }
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var after = await verify.Set<AdminMfaRecoveryResult>().AsNoTracking().SingleAsync(x => x.Id == resultId);
                Assert.Equal(before.HandleHash, after.HandleHash);
                Assert.Equal(before.Ciphertext, after.Ciphertext);
                Assert.Equal(before.Nonce, after.Nonce);
                Assert.Equal(before.Tag, after.Tag);
                Assert.Equal(before.ExpiresAt, after.ExpiresAt);

                var successCount = await verify.SecurityAuditEvents.CountAsync(x =>
                    x.AccountId == account.Id && x.EventType == "admin.mfa.recovery_result.retrieved");
                var deniedCount = await verify.SecurityAuditEvents.CountAsync(x =>
                    x.AccountId == account.Id && x.EventType == "admin.mfa.recovery_result.retrieval.denied");
                Assert.Equal(scenario == "valid" ? 2 : 0, successCount);
                Assert.Equal(scenario == "valid" ? 0 : 2, deniedCount);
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
