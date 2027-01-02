using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminSqlServerMigrationTests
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

    private static string CreateTotpCode(string base32Secret, DateTimeOffset now)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var key = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in base32Secret)
        {
            var value = alphabet.IndexOf(character);
            if (value < 0) throw new FormatException("Invalid Base32 test secret.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                key.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        var step = now.ToUnixTimeSeconds() / 30;
        var counter = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(step));
        var hash = HMACSHA1.HashData(key.ToArray(), counter);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) |
                     ((hash[offset + 1] & 0xff) << 16) |
                     ((hash[offset + 2] & 0xff) << 8) |
                     (hash[offset + 3] & 0xff);
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<Guid> GetSingleAdminSessionIdAsync(DbContextOptions<EduPlatformDbContext> options, Guid adminAccountId)
    {
        await using var context = new EduPlatformDbContext(options);
        return await context.AdminSessions.Where(x => x.AdminAccountId == adminAccountId && x.RevokedAt == null)
            .Select(x => x.Id).SingleAsync();
    }

    private static async Task<bool> SaveMfaActivationAsync(EduPlatformDbContext context)
    {
        try
        {
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    [Fact]
    public async Task AllMigrationsApplyAndSqlServerEnforcesAuditAndTotpReplayProtection()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return; // The dedicated SQL Server CI job supplies this connection string.

        var databaseName = $"EduPlatformMigration_{Guid.NewGuid():N}";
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
            await using (var context = new EduPlatformDbContext(options))
            {
                await context.Database.MigrateAsync();
                var applied = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("202612260010_AddAdminTotpReplacementChallenge", applied);
                Assert.Contains("202612270011_AddAdminSignInLockout", applied);
                Assert.Contains("202612270012_AddStructuredRbacAuditAttribution", applied);
                Assert.Contains("202612270013_AddStructuredRbacAuditRoleTarget", applied);
                Assert.Contains("202612280001_AddAdminMfaRecoveryHandle", applied);
                Assert.Contains("202612280002_AddAdminMfaRecoveryResults", applied);
                Assert.Contains("202612270001_AddAdminRbacRevocationAttribution", applied);
                Assert.True(await context.AdminPermissions.AnyAsync(x => x.Code == "admin.security.manage-mfa"));

                var identityTransaction = new AdminIdentityTransaction(context);
                await identityTransaction.ExecuteAsync(
                    async ct =>
                    {
                        var outerTransaction = context.Database.CurrentTransaction;
                        Assert.NotNull(outerTransaction);
                        var nestedResult = await identityTransaction.ExecuteAsync(
                            _ => Task.FromResult(true),
                            _ => false,
                            ct);
                        Assert.True(nestedResult);
                        Assert.Same(outerTransaction, context.Database.CurrentTransaction);
                        return nestedResult;
                    },
                    result => result,
                    CancellationToken.None);

                Assert.Contains("202612250006_InitialAdminIdentity", applied);
                Assert.Contains("202612250007_InitialAdminRbac", applied);
                Assert.Contains("202612250008_InitialSecurityAuditEvents", applied);
                Assert.Contains("202612250009_PreventAdminTotpReplay", applied);

                var tableCount = await context.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'identity' AND TABLE_NAME IN ('AdminAccounts', 'AdminSessions', 'AdminRoles', 'SecurityAuditEvents')")
                    .SingleAsync();
                Assert.Equal(4, tableCount);

                var courseOfferTableCount = await context.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'commerce' AND TABLE_NAME = 'CourseOffers'")
                    .SingleAsync();
                Assert.Equal(1, courseOfferTableCount);

                var offerConstraints = await context.Database.SqlQueryRaw<string>(
                    "SELECT [name] AS [Value] FROM sys.check_constraints WHERE [parent_object_id] = OBJECT_ID(N'[commerce].[CourseOffers]')")
                    .ToListAsync();
                Assert.Contains("CK_CourseOffers_ListPrice", offerConstraints);
                Assert.Contains("CK_CourseOffers_Discount", offerConstraints);
                Assert.Contains("CK_CourseOffers_TeacherShare", offerConstraints);
                Assert.Contains("CK_CourseOffers_Currency", offerConstraints);

                // Roll back the complete schema to the initial database state, then re-apply every migration.
                // Using EF Core's documented initial-database target avoids relying on migration-name lookup.
                var migrator = context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
                await migrator.MigrateAsync("0");
                await migrator.MigrateAsync();
                var reapplied = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("202612250009_PreventAdminTotpReplay", reapplied);
                Assert.Contains("202612270012_AddStructuredRbacAuditAttribution", reapplied);
                Assert.Contains("202612270013_AddStructuredRbacAuditRoleTarget", reapplied);
                Assert.Contains("202612280002_AddAdminMfaRecoveryResults", reapplied);

                context.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
                    DateTimeOffset.UtcNow, "integration.audit.insert", null, null, "success", "sqlserver-test"));
                await context.SaveChangesAsync();

                await Assert.ThrowsAsync<SqlException>(() =>
                    context.Database.ExecuteSqlRawAsync(
                        "UPDATE [identity].[SecurityAuditEvents] SET [Outcome] = 'tampered'"));
                await Assert.ThrowsAsync<SqlException>(() =>
                    context.Database.ExecuteSqlRawAsync(
                        "DELETE FROM [identity].[SecurityAuditEvents]"));
            }

            var now = DateTimeOffset.UtcNow;
            var account = AdminAccount.Create($"sqltest-{Guid.NewGuid():N}", "integration-test-hash", now);
            account.SetPendingTotpSecret("encrypted-integration-secret", now);
            account.EnableTotp(now);
            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.AdminAccounts.Add(account);
                await seed.SaveChangesAsync();
            }

            // Failed administrator sign-ins are counted atomically in SQL Server.
            // The fifth failure locks the account for fifteen minutes and both MFA paths
            // must refuse authentication while the lock is active.
            var lockoutNow = DateTimeOffset.UtcNow;
            var lockoutAccount = AdminAccount.Create(
                $"sqllockout-{Guid.NewGuid():N}", "integration-lockout-hash", lockoutNow);
            lockoutAccount.SetPendingTotpSecret("encrypted-lockout-secret", lockoutNow);
            lockoutAccount.EnableTotp(lockoutNow);
            const string lockoutRecoveryHash = "lockout-recovery-code-hash";
            await using (var seedLockout = new EduPlatformDbContext(options))
            {
                seedLockout.AdminAccounts.Add(lockoutAccount);
                seedLockout.AdminRecoveryCodes.Add(
                    AdminRecoveryCode.Create(lockoutAccount.Id, lockoutRecoveryHash, lockoutNow));
                await seedLockout.SaveChangesAsync();
            }

            await using (var lockoutContext = new EduPlatformDbContext(options))
            {
                var accounts = new AdminAccountRepository(lockoutContext);
                for (var attempt = 0; attempt < 5; attempt++)
                    await accounts.RegisterFailedSignInAsync(
                        lockoutAccount.Id, lockoutNow.AddSeconds(attempt), CancellationToken.None);

                var persisted = await lockoutContext.AdminAccounts.SingleAsync(x => x.Id == lockoutAccount.Id);
                Assert.Equal(5, persisted.FailedSignInAttempts);
                Assert.Equal(lockoutNow.AddSeconds(4).AddMinutes(15), persisted.LockedOutUntil);

                var recoveryCodes = new AdminRecoveryCodeRepository(lockoutContext);
                Assert.False(await recoveryCodes.TryConsumeAsync(
                    lockoutAccount.Id, lockoutRecoveryHash, lockoutNow.AddSeconds(5), CancellationToken.None));
                Assert.False(await accounts.TryConsumeTotpStepAsync(
                    lockoutAccount.Id, 7654321, lockoutNow.AddSeconds(5), CancellationToken.None));

                var afterLockout = lockoutNow.AddMinutes(16);
                Assert.True(await recoveryCodes.TryConsumeAsync(
                    lockoutAccount.Id, lockoutRecoveryHash, afterLockout, CancellationToken.None));
                await accounts.ClearFailedSignInAttemptsAsync(
                    lockoutAccount.Id, afterLockout, CancellationToken.None);

                var unlocked = await lockoutContext.AdminAccounts.SingleAsync(x => x.Id == lockoutAccount.Id);
                Assert.Equal(0, unlocked.FailedSignInAttempts);
                Assert.Null(unlocked.LockedOutUntil);

                // A failed attempt after the lock expires starts a fresh counter window.
                await accounts.RegisterFailedSignInAsync(
                    lockoutAccount.Id, afterLockout.AddSeconds(1), CancellationToken.None);
                var afterExpiredLockout = await lockoutContext.AdminAccounts
                    .SingleAsync(x => x.Id == lockoutAccount.Id);
                Assert.Equal(1, afterExpiredLockout.FailedSignInAttempts);
                Assert.Null(afterExpiredLockout.LockedOutUntil);
            }

            // Authorization must evaluate the active session and the current role grant
            // in one SQL query, so a revocation cannot slip between two independent reads.
            var authorizationNow = now.AddSeconds(1);
            var authorizationSession = AdminSession.Create(
                account.Id, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                authorizationNow, authorizationNow.AddDays(30), "sqlserver-authorization");
            var authorizationActor = AdminAccount.Create(
                $"sqlactor-{Guid.NewGuid():N}", "integration-authorization-actor-hash", authorizationNow);
            var authorizationRole = AdminRole.Create(
                $"sqlrole-{Guid.NewGuid():N}", "SQL Server authorization test role", false, authorizationNow);
            var authorizationAssignment = AdminAccountRole.Assign(
                account.Id, authorizationRole.Id, authorizationNow, authorizationActor.Id);
            var authorizationGrant = AdminRolePermission.Grant(
                authorizationRole.Id, "courses.publish", authorizationNow, authorizationActor.Id);
            await using (var seedAuthorization = new EduPlatformDbContext(options))
            {
                seedAuthorization.AdminAccounts.Add(authorizationActor);
                seedAuthorization.AdminSessions.Add(authorizationSession);
                seedAuthorization.AdminRoles.Add(authorizationRole);
                seedAuthorization.AdminPermissions.Add(AdminPermission.Create(
                    "courses.publish", "Publish courses in SQL Server authorization tests.", authorizationNow));
                seedAuthorization.AdminAccountRoles.Add(authorizationAssignment);
                seedAuthorization.AdminRolePermissions.Add(authorizationGrant);
                await seedAuthorization.SaveChangesAsync();
            }

            await using (var authorizationContext = new EduPlatformDbContext(options))
            {
                var authorizationRepository = new AdminAuthorizationRepository(authorizationContext);
                Assert.True(await authorizationRepository.HasPermissionForActiveSessionAsync(
                    account.Id, authorizationSession.Id, "courses.publish", authorizationNow,
                    TimeSpan.FromDays(30), CancellationToken.None));
                Assert.False(await authorizationRepository.HasPermissionForActiveSessionAsync(
                    account.Id, authorizationSession.Id, "courses.delete", authorizationNow,
                    TimeSpan.FromDays(30), CancellationToken.None));

                var structuredAudit = SecurityAuditEvent.CreateRbac(
                    authorizationNow, authorizationActor.Id, authorizationSession.Id, null, authorizationRole.Id,
                    "permission.grant", "admin-role-permission", authorizationGrant.Id,
                    "Approved integration-test grant", Guid.NewGuid(), "success", "sqlserver-integration");
                await new SecurityAuditRepository(authorizationContext).AppendAsync(
                    structuredAudit, CancellationToken.None);
                var persistedAudit = await authorizationContext.SecurityAuditEvents
                    .SingleAsync(x => x.Id == structuredAudit.Id);
                Assert.Equal(authorizationActor.Id, persistedAudit.ActorAdminAccountId);
                Assert.Equal(authorizationSession.Id, persistedAudit.ActorSessionId);
                Assert.Null(persistedAudit.TargetAdminAccountId);
                Assert.Equal(authorizationRole.Id, persistedAudit.TargetRoleId);
                Assert.Equal(authorizationGrant.Id, persistedAudit.ResourceId);
                Assert.NotEqual(Guid.Empty, persistedAudit.CorrelationId);

                // A failed structured audit insert must roll back a preceding RBAC mutation
                // in the same serializable identity transaction.
                await using (var rollbackContext = new EduPlatformDbContext(options))
                {
                    var rollbackGrant = await rollbackContext.AdminRolePermissions
                        .SingleAsync(x => x.Id == authorizationGrant.Id);
                    var transaction = new AdminIdentityTransaction(rollbackContext);
                    await Assert.ThrowsAsync<DbUpdateException>(() => transaction.ExecuteAsync(
                        async ct =>
                        {
                            rollbackGrant.Revoke(
                                authorizationNow.AddMilliseconds(1), authorizationActor.Id,
                                "Rollback test: audit must be atomic");
                            await rollbackContext.SaveChangesAsync(ct);
                            var invalidAudit = SecurityAuditEvent.CreateRbac(
                                authorizationNow.AddMilliseconds(1), Guid.NewGuid(), authorizationSession.Id,
                                null, authorizationRole.Id, "permission.grant.revoke", "admin-role-permission",
                                authorizationGrant.Id, "Injected invalid actor reference",
                                Guid.NewGuid(), "success", "sqlserver-integration");
                            await new SecurityAuditRepository(rollbackContext).AppendAsync(invalidAudit, ct);
                            return true;
                        },
                        _ => true,
                        CancellationToken.None));
                }

                await using (var verifyRollback = new EduPlatformDbContext(options))
                {
                    var unchangedGrant = await verifyRollback.AdminRolePermissions
                        .SingleAsync(x => x.Id == authorizationGrant.Id);
                    Assert.True(unchangedGrant.IsActive);
                    Assert.False(await verifyRollback.SecurityAuditEvents.AnyAsync(
                        x => x.Reason == "Injected invalid actor reference"));
                }

                var persistedGrant = await authorizationContext.AdminRolePermissions
                    .SingleAsync(x => x.Id == authorizationGrant.Id);
                persistedGrant.Revoke(authorizationNow.AddSeconds(1), authorizationActor.Id, "Integration test permission revocation");
                await authorizationContext.SaveChangesAsync();

                Assert.False(await authorizationRepository.HasPermissionForActiveSessionAsync(
                    account.Id, authorizationSession.Id, "courses.publish", authorizationNow.AddSeconds(2),
                    TimeSpan.FromDays(30), CancellationToken.None));
            }

            // SQL Server rowversion must reject a second concurrent MFA activation
            // based on the same pending account snapshot.
            var concurrentMfaNow = DateTimeOffset.UtcNow;
            var concurrentMfaAccount = AdminAccount.Create(
                $"sqlmfacas-{Guid.NewGuid():N}", "integration-mfa-concurrency-hash", concurrentMfaNow);
            concurrentMfaAccount.SetPendingTotpSecret("encrypted-concurrent-mfa-secret", concurrentMfaNow);
            await using (var seedConcurrentMfa = new EduPlatformDbContext(options))
            {
                seedConcurrentMfa.AdminAccounts.Add(concurrentMfaAccount);
                await seedConcurrentMfa.SaveChangesAsync();
            }

            await using var firstMfaContext = new EduPlatformDbContext(options);
            await using var secondMfaContext = new EduPlatformDbContext(options);
            var firstMfaAccount = await firstMfaContext.AdminAccounts
                .SingleAsync(x => x.Id == concurrentMfaAccount.Id);
            var secondMfaAccount = await secondMfaContext.AdminAccounts
                .SingleAsync(x => x.Id == concurrentMfaAccount.Id);
            firstMfaAccount.EnableTotp(concurrentMfaNow, 987654);
            secondMfaAccount.EnableTotp(concurrentMfaNow, 987654);

            var concurrentMfaResults = await Task.WhenAll(
                SaveMfaActivationAsync(firstMfaContext),
                SaveMfaActivationAsync(secondMfaContext));
            Assert.Single(concurrentMfaResults, succeeded => succeeded);
            Assert.Single(concurrentMfaResults, succeeded => !succeeded);

            await using (var verifyConcurrentMfa = new EduPlatformDbContext(options))
            {
                var persisted = await verifyConcurrentMfa.AdminAccounts
                    .SingleAsync(x => x.Id == concurrentMfaAccount.Id);
                Assert.Equal(AdminAccountStatus.Active, persisted.Status);
                Assert.Equal(987654, persisted.LastTotpAcceptedStep);
            }

            await using var firstContext = new EduPlatformDbContext(options);
            await using var secondContext = new EduPlatformDbContext(options);
            var firstRepository = new AdminAccountRepository(firstContext);
            var secondRepository = new AdminAccountRepository(secondContext);
            var attempts = await Task.WhenAll(
                firstRepository.TryConsumeTotpStepAsync(account.Id, 123456, now, CancellationToken.None),
                secondRepository.TryConsumeTotpStepAsync(account.Id, 123456, now, CancellationToken.None));

            Assert.Single(attempts, accepted => accepted);
            Assert.Single(attempts, accepted => !accepted);

            // Force SQL Server to reject refresh/logout audit inserts. The enclosing identity
            // transaction must roll back the preceding session/token mutations as well.
            var rawRefreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            var refreshTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken)));
            var sessionNow = DateTimeOffset.UtcNow;
            var adminSession = AdminSession.Create(
                account.Id, refreshTokenHash, sessionNow, sessionNow.AddDays(30), "sqlserver-integration");
            await using (var seedSession = new EduPlatformDbContext(options))
            {
                seedSession.AdminSessions.Add(adminSession);
                await seedSession.SaveChangesAsync();
                await seedSession.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectAdminSessionAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] IN ('admin.session.created', 'admin.session.refresh', 'admin.session.logout'))
                        BEGIN
                            THROW 51000, 'Injected audit failure for integration test.', 1;
                        END
                    END
                    """);
            }

            var sessionsBeforeFailedCreate = 0;
            await using (var countBefore = new EduPlatformDbContext(options))
            {
                sessionsBeforeFailedCreate = await countBefore.AdminSessions.CountAsync(x => x.AdminAccountId == account.Id);
            }

            await using (var createContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(createContext),
                    new AdminSessionRepository(createContext),
                    new SecurityAuditRepository(createContext),
                    new AdminIdentityTransaction(createContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.CreateAsync(account.Id, "sqlserver-create-rollback", CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyCreate = new EduPlatformDbContext(options))
            {
                Assert.Equal(
                    sessionsBeforeFailedCreate,
                    await verifyCreate.AdminSessions.CountAsync(x => x.AdminAccountId == account.Id));
            }

            await using (var refreshContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(refreshContext),
                    new AdminSessionRepository(refreshContext),
                    new SecurityAuditRepository(refreshContext),
                    new AdminIdentityTransaction(refreshContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.RotateAsync(rawRefreshToken, CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyRefresh = new EduPlatformDbContext(options))
            {
                var persistedSession = await verifyRefresh.AdminSessions.SingleAsync(x => x.Id == adminSession.Id);
                Assert.Equal(refreshTokenHash, persistedSession.RefreshTokenHash);
                Assert.Null(persistedSession.RevokedAt);
                Assert.False(await verifyRefresh.ConsumedAdminRefreshTokens.AnyAsync(x => x.TokenHash == refreshTokenHash));
            }

            await using (var logoutContext = new EduPlatformDbContext(options))
            {
                var service = new AdminSessionService(
                    new AdminAccountRepository(logoutContext),
                    new AdminSessionRepository(logoutContext),
                    new SecurityAuditRepository(logoutContext),
                    new AdminIdentityTransaction(logoutContext),
                    new FixedTimeProvider(sessionNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    service.RevokeByRefreshTokenAsync(rawRefreshToken, CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyLogout = new EduPlatformDbContext(options))
            {
                var persistedSession = await verifyLogout.AdminSessions.SingleAsync(x => x.Id == adminSession.Id);
                Assert.Null(persistedSession.RevokedAt);
                Assert.Equal(refreshTokenHash, persistedSession.RefreshTokenHash);
            }

            // Exercise the real recovery-code sign-in path with nested session creation.
            // A failure in the innermost session-created audit must roll back the consumed
            // recovery code and the preceding recovery-code audit event as well.
            var signInNow = DateTimeOffset.UtcNow;
            const string signInPassword = "integration-password-long";
            const string recoveryCode = "A1B2C3D4E5F607182930";
            var passwordHasher = new AdminPasswordHasher();
            var signInAccount = AdminAccount.Create(
                $"sqlsignin-{Guid.NewGuid():N}", passwordHasher.Hash(signInPassword), signInNow);
            signInAccount.SetPendingTotpSecret("integration-encrypted-secret", signInNow);
            signInAccount.EnableTotp(signInNow);
            var recoveryCodeGenerator = new AdminRecoveryCodeGenerator();
            var recoveryCodeHash = recoveryCodeGenerator.Hash(recoveryCode);
            await using (var seedSignIn = new EduPlatformDbContext(options))
            {
                seedSignIn.AdminAccounts.Add(signInAccount);
                seedSignIn.AdminRecoveryCodes.Add(
                    AdminRecoveryCode.Create(signInAccount.Id, recoveryCodeHash, signInNow));
                await seedSignIn.SaveChangesAsync();
            }

            var totpConfiguration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AdminSecurity:TotpEncryptionKey"] =
                        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                })
                .Build();

            await using (var signInContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(signInContext);
                var sessionService = new AdminSessionService(
                    accountRepository,
                    new AdminSessionRepository(signInContext),
                    new SecurityAuditRepository(signInContext),
                    new AdminIdentityTransaction(signInContext),
                    new FixedTimeProvider(signInNow));
                var signInService = new AdminSignInService(
                    accountRepository,
                    passwordHasher,
                    new AdminTotpService(totpConfiguration),
                    new AdminRecoveryCodeRepository(signInContext),
                    recoveryCodeGenerator,
                    sessionService,
                    new SecurityAuditRepository(signInContext),
                    new AdminIdentityTransaction(signInContext),
                    new FixedTimeProvider(signInNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    signInService.SignInWithRecoveryCodeAsync(
                        signInAccount.Username, signInPassword, recoveryCode, "sqlserver-nested-signin",
                        CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51000, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyFailedSignIn = new EduPlatformDbContext(options))
            {
                var persistedCode = await verifyFailedSignIn.AdminRecoveryCodes.SingleAsync(
                    x => x.AdminAccountId == signInAccount.Id);
                Assert.Null(persistedCode.ConsumedAt);
                Assert.False(await verifyFailedSignIn.AdminSessions.AnyAsync(
                    x => x.AdminAccountId == signInAccount.Id));
                Assert.False(await verifyFailedSignIn.SecurityAuditEvents.AnyAsync(
                    x => x.AccountId == signInAccount.Id &&
                         x.EventType == "admin.recovery_code.consumed"));
            }

            await using (var removeFailureTrigger = new EduPlatformDbContext(options))
            {
                await removeFailureTrigger.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectAdminSessionAudit]");
            }

            await using (var retrySignInContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(retrySignInContext);
                var sessionService = new AdminSessionService(
                    accountRepository,
                    new AdminSessionRepository(retrySignInContext),
                    new SecurityAuditRepository(retrySignInContext),
                    new AdminIdentityTransaction(retrySignInContext),
                    new FixedTimeProvider(signInNow));
                var signInService = new AdminSignInService(
                    accountRepository,
                    passwordHasher,
                    new AdminTotpService(totpConfiguration),
                    new AdminRecoveryCodeRepository(retrySignInContext),
                    recoveryCodeGenerator,
                    sessionService,
                    new SecurityAuditRepository(retrySignInContext),
                    new AdminIdentityTransaction(retrySignInContext),
                    new FixedTimeProvider(signInNow));

                var created = await signInService.SignInWithRecoveryCodeAsync(
                    signInAccount.Username, signInPassword, recoveryCode, "sqlserver-nested-signin",
                    CancellationToken.None);
                Assert.NotNull(created);
                Assert.Equal(10, created!.RecoveryCodes?.Count);
            }

            await using (var verifySuccessfulSignIn = new EduPlatformDbContext(options))
            {
                var persistedCode = await verifySuccessfulSignIn.AdminRecoveryCodes.SingleAsync(
                    x => x.AdminAccountId == signInAccount.Id && x.CodeHash == recoveryCodeHash);
                Assert.NotNull(persistedCode.ConsumedAt);
                Assert.Equal(11, await verifySuccessfulSignIn.AdminRecoveryCodes.CountAsync(
                    x => x.AdminAccountId == signInAccount.Id));
                Assert.Equal(10, await verifySuccessfulSignIn.AdminRecoveryCodes.CountAsync(
                    x => x.AdminAccountId == signInAccount.Id && x.ConsumedAt == null));
                Assert.Single(await verifySuccessfulSignIn.AdminSessions
                    .Where(x => x.AdminAccountId == signInAccount.Id).ToListAsync());
                Assert.Single(await verifySuccessfulSignIn.SecurityAuditEvents
                    .Where(x => x.AccountId == signInAccount.Id &&
                                x.EventType == "admin.recovery_code.consumed").ToListAsync());
                Assert.Single(await verifySuccessfulSignIn.SecurityAuditEvents
                    .Where(x => x.AccountId == signInAccount.Id &&
                                x.EventType == "admin.recovery_codes.rotated").ToListAsync());
                Assert.Single(await verifySuccessfulSignIn.SecurityAuditEvents
                    .Where(x => x.AccountId == signInAccount.Id &&
                                x.EventType == "admin.session.created").ToListAsync());
            }


            // Verify the real TOTP sign-in path participates in the outer transaction
            // while AdminSessionService.CreateAsync performs its nested transaction call.
            var totpSignInNow = DateTimeOffset.UtcNow;
            const string totpSignInPassword = "integration-totp-password-long";
            const string totpSecret = "JBSWY3DPEHPK3PXP";
            var totpAccount = AdminAccount.Create(
                $"sqltotp-{Guid.NewGuid():N}", passwordHasher.Hash(totpSignInPassword), totpSignInNow);
            var totpService = new AdminTotpService(totpConfiguration);
            var totpEncryptedSecret = totpService.ProtectSecret(totpSecret);
            totpAccount.SetPendingTotpSecret(totpEncryptedSecret, totpSignInNow);
            totpAccount.EnableTotp(totpSignInNow);
            await using (var seedTotpSignIn = new EduPlatformDbContext(options))
            {
                seedTotpSignIn.AdminAccounts.Add(totpAccount);
                await seedTotpSignIn.SaveChangesAsync();
            }

            var validTotpCode = CreateTotpCode(totpSecret, totpSignInNow);
            var expectedTotpStep = totpSignInNow.ToUnixTimeSeconds() / 30;

            // If session creation audit fails, the accepted TOTP step must roll back
            // with the session insert so the same code can be retried safely.
            await using (var createTotpFailureTrigger = new EduPlatformDbContext(options))
            {
                await createTotpFailureTrigger.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectAdminTotpSessionAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] = 'admin.session.created'
                        )
                        BEGIN
                            THROW 51001, 'Injected TOTP sign-in audit failure for integration test.', 1;
                        END
                    END
                    """);
            }

            await using (var failedTotpSignInContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(failedTotpSignInContext);
                var sessionService = new AdminSessionService(
                    accountRepository,
                    new AdminSessionRepository(failedTotpSignInContext),
                    new SecurityAuditRepository(failedTotpSignInContext),
                    new AdminIdentityTransaction(failedTotpSignInContext),
                    new FixedTimeProvider(totpSignInNow));
                var signInService = new AdminSignInService(
                    accountRepository,
                    passwordHasher,
                    totpService,
                    new AdminRecoveryCodeRepository(failedTotpSignInContext),
                    recoveryCodeGenerator,
                    sessionService,
                    new SecurityAuditRepository(failedTotpSignInContext),
                    new AdminIdentityTransaction(failedTotpSignInContext),
                    new FixedTimeProvider(totpSignInNow));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    signInService.SignInAsync(
                        totpAccount.Username, totpSignInPassword, validTotpCode, "sqlserver-totp-failed-signin",
                        CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51001, ((SqlException)exception.InnerException!).Number);
            }

            await using (var removeTotpFailureTrigger = new EduPlatformDbContext(options))
            {
                await removeTotpFailureTrigger.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectAdminTotpSessionAudit]");
            }

            await using (var verifyFailedTotpSignIn = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verifyFailedTotpSignIn.AdminAccounts.SingleAsync(x => x.Id == totpAccount.Id);
                Assert.Null(persistedAccount.LastTotpAcceptedStep);
                Assert.False(await verifyFailedTotpSignIn.AdminSessions
                    .AnyAsync(x => x.AdminAccountId == totpAccount.Id));
                Assert.False(await verifyFailedTotpSignIn.SecurityAuditEvents
                    .AnyAsync(x => x.AccountId == totpAccount.Id &&
                                   x.EventType == "admin.session.created"));
            }

            // Retry the exact same TOTP code after the failed transaction.
            await using (var totpSignInContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(totpSignInContext);
                var sessionService = new AdminSessionService(
                    accountRepository,
                    new AdminSessionRepository(totpSignInContext),
                    new SecurityAuditRepository(totpSignInContext),
                    new AdminIdentityTransaction(totpSignInContext),
                    new FixedTimeProvider(totpSignInNow));
                var signInService = new AdminSignInService(
                    accountRepository,
                    passwordHasher,
                    totpService,
                    new AdminRecoveryCodeRepository(totpSignInContext),
                    recoveryCodeGenerator,
                    sessionService,
                    new SecurityAuditRepository(totpSignInContext),
                    new AdminIdentityTransaction(totpSignInContext),
                    new FixedTimeProvider(totpSignInNow));

                var created = await signInService.SignInAsync(
                    totpAccount.Username, totpSignInPassword, validTotpCode, "sqlserver-totp-nested-signin",
                    CancellationToken.None);
                Assert.NotNull(created);
            }

            await using (var verifyTotpSignIn = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verifyTotpSignIn.AdminAccounts.SingleAsync(x => x.Id == totpAccount.Id);
                Assert.Equal(expectedTotpStep, persistedAccount.LastTotpAcceptedStep);
                Assert.Single(await verifyTotpSignIn.AdminSessions
                    .Where(x => x.AdminAccountId == totpAccount.Id).ToListAsync());
                Assert.Single(await verifyTotpSignIn.SecurityAuditEvents
                    .Where(x => x.AccountId == totpAccount.Id &&
                                x.EventType == "admin.session.created").ToListAsync());
            }

            // A failed MFA replacement audit must roll back the factor swap, recovery-code
            // consumption/rotation, session revocation, and fresh-session creation together.
            var replacementNow = totpSignInNow.AddSeconds(30);
            const string replacementSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
            const string replacementRecoveryCode = "REPLACE-RECOVERY-ONE-TIME";
            const string replacementRecoveryHandle = "migration-test-recovery-handle";
            var replacementCode = CreateTotpCode(replacementSecret, replacementNow);
            var replacementEncryptedSecret = totpService.ProtectSecret(replacementSecret);
            var oldSessionId = await GetSingleAdminSessionIdAsync(options, totpAccount.Id);
            await using (var seedReplacement = new EduPlatformDbContext(options))
            {
                var persistedAccount = await seedReplacement.AdminAccounts.SingleAsync(x => x.Id == totpAccount.Id);
                persistedAccount.SetPendingTotpReplacement(
                    replacementEncryptedSecret, replacementNow.AddMinutes(10), replacementNow,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(replacementRecoveryHandle))));
                seedReplacement.AdminRecoveryCodes.Add(AdminRecoveryCode.Create(
                    totpAccount.Id, recoveryCodeGenerator.Hash(replacementRecoveryCode), replacementNow));
                await seedReplacement.SaveChangesAsync();
            }

            await using (var createReplacementFailureTrigger = new EduPlatformDbContext(options))
            {
                await createReplacementFailureTrigger.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectAdminMfaReplacementAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] = 'admin.mfa.replaced'
                        )
                        BEGIN
                            THROW 51002, 'Injected administrator MFA replacement audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var failedReplacementContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(failedReplacementContext);
                var recoveryRepository = new AdminRecoveryCodeRepository(failedReplacementContext);
                var sessionRepository = new AdminSessionRepository(failedReplacementContext);
                var auditRepository = new SecurityAuditRepository(failedReplacementContext);
                var transaction = new AdminIdentityTransaction(failedReplacementContext);
                var sessionService = new AdminSessionService(
                    accountRepository, sessionRepository, auditRepository, transaction,
                    new FixedTimeProvider(replacementNow));
                var replacementService = new AdminMfaReplacementService(
                    accountRepository, passwordHasher, totpService, recoveryRepository,
                    recoveryCodeGenerator, sessionRepository, sessionService, auditRepository,
                    transaction, new FixedTimeProvider(replacementNow),
                    new AdminMfaRecoveryResultRepository(failedReplacementContext), CreateRecoveryResultProtector());

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    replacementService.ConfirmAsync(
                        totpAccount.Id, totpSignInPassword, null, replacementRecoveryCode,
                        replacementCode, "sqlserver-mfa-replacement", replacementRecoveryHandle, CancellationToken.None));
                Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(51002, ((SqlException)exception.InnerException!).Number);
            }

            await using (var verifyFailedReplacement = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verifyFailedReplacement.AdminAccounts.SingleAsync(x => x.Id == totpAccount.Id);
                Assert.Equal(totpEncryptedSecret, persistedAccount.TotpSecretEncrypted);
                Assert.Equal(replacementEncryptedSecret, persistedAccount.TotpReplacementSecretEncrypted);
                Assert.Equal(replacementNow.AddMinutes(10), persistedAccount.TotpReplacementExpiresAt);
                var recovery = await verifyFailedReplacement.AdminRecoveryCodes.SingleAsync(
                    x => x.AdminAccountId == totpAccount.Id &&
                         x.CodeHash == recoveryCodeGenerator.Hash(replacementRecoveryCode));
                Assert.Null(recovery.ConsumedAt);
                var oldSession = await verifyFailedReplacement.AdminSessions.SingleAsync(x => x.Id == oldSessionId);
                Assert.Null(oldSession.RevokedAt);
                Assert.False(await verifyFailedReplacement.SecurityAuditEvents.AnyAsync(
                    x => x.AccountId == totpAccount.Id && x.EventType == "admin.mfa.replaced"));
            }

            await using (var removeReplacementFailureTrigger = new EduPlatformDbContext(options))
            {
                await removeReplacementFailureTrigger.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectAdminMfaReplacementAudit]");
            }

            await using (var retryReplacementContext = new EduPlatformDbContext(options))
            {
                var accountRepository = new AdminAccountRepository(retryReplacementContext);
                var recoveryRepository = new AdminRecoveryCodeRepository(retryReplacementContext);
                var sessionRepository = new AdminSessionRepository(retryReplacementContext);
                var auditRepository = new SecurityAuditRepository(retryReplacementContext);
                var transaction = new AdminIdentityTransaction(retryReplacementContext);
                var sessionService = new AdminSessionService(
                    accountRepository, sessionRepository, auditRepository, transaction,
                    new FixedTimeProvider(replacementNow));
                var replacementService = new AdminMfaReplacementService(
                    accountRepository, passwordHasher, totpService, recoveryRepository,
                    recoveryCodeGenerator, sessionRepository, sessionService, auditRepository,
                    transaction, new FixedTimeProvider(replacementNow),
                    new AdminMfaRecoveryResultRepository(retryReplacementContext), CreateRecoveryResultProtector());

                var result = await replacementService.ConfirmAsync(
                    totpAccount.Id, totpSignInPassword, null, replacementRecoveryCode,
                    replacementCode, "sqlserver-mfa-replacement", replacementRecoveryHandle, CancellationToken.None);
                Assert.NotNull(result);
                Assert.Equal(10, result!.RecoveryCodes.Count);
            }

            await using (var verifySuccessfulReplacement = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verifySuccessfulReplacement.AdminAccounts.SingleAsync(x => x.Id == totpAccount.Id);
                Assert.Equal(replacementEncryptedSecret, persistedAccount.TotpSecretEncrypted);
                Assert.Null(persistedAccount.TotpReplacementSecretEncrypted);
                Assert.Null(persistedAccount.TotpReplacementExpiresAt);
                var oldSession = await verifySuccessfulReplacement.AdminSessions.SingleAsync(x => x.Id == oldSessionId);
                Assert.NotNull(oldSession.RevokedAt);
                Assert.Single(await verifySuccessfulReplacement.AdminSessions
                    .Where(x => x.AdminAccountId == totpAccount.Id && x.RevokedAt == null).ToListAsync());
                var recovery = await verifySuccessfulReplacement.AdminRecoveryCodes.SingleAsync(
                    x => x.AdminAccountId == totpAccount.Id &&
                         x.CodeHash == recoveryCodeGenerator.Hash(replacementRecoveryCode));
                Assert.NotNull(recovery.ConsumedAt);
                Assert.Equal(10, await verifySuccessfulReplacement.AdminRecoveryCodes.CountAsync(
                    x => x.AdminAccountId == totpAccount.Id && x.ConsumedAt == null));
                Assert.Single(await verifySuccessfulReplacement.SecurityAuditEvents
                    .Where(x => x.AccountId == totpAccount.Id && x.EventType == "admin.mfa.replaced").ToListAsync());
            }

            // An already-issued access token must stop authorizing requests as soon
            // as the administrator account is suspended, without waiting for token expiry.
            await using (var authorizationContext = new EduPlatformDbContext(options))
            {
                var authorizedSession = await authorizationContext.AdminSessions
                    .SingleAsync(x => x.AdminAccountId == totpAccount.Id && x.RevokedAt == null);
                var authorizationRepository = new AdminAuthorizationRepository(authorizationContext);
                Assert.True(await authorizationRepository.IsSessionActiveAsync(
                    totpAccount.Id, authorizedSession.Id, totpSignInNow, TimeSpan.FromDays(30), CancellationToken.None));

                var persistedAccount = await authorizationContext.AdminAccounts
                    .SingleAsync(x => x.Id == totpAccount.Id);
                persistedAccount.Suspend(totpSignInNow.AddMinutes(1));
                await authorizationContext.SaveChangesAsync();

                Assert.False(await authorizationRepository.IsSessionActiveAsync(
                    totpAccount.Id, authorizedSession.Id, totpSignInNow.AddMinutes(1),
                    TimeSpan.FromDays(30), CancellationToken.None));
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
