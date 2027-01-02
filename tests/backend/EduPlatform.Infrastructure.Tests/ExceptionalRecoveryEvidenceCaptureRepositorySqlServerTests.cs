using System.Security.Cryptography;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryEvidenceCaptureRepositorySqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task CaptureStoresFourEncryptedSnapshotsAndAuditsDuplicateWithoutDuplicatingEvidence()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformRecoveryCapture_{Guid.NewGuid():N}";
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
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
            var student = StudentAccount.Create("+989" + Random.Shared.NextInt64(100000000, 999999999), now);
            student.VerifyPhone();

            var admin = AdminAccount.Create($"recoverycapture{Guid.NewGuid():N}", "test-password-hash", now);
            admin.SetPendingTotpSecret("encrypted-test-totp", now);
            admin.EnableTotp(now, 100);
            var adminSession = AdminSession.Create(admin.Id,
                Convert.ToHexString(SHA256.HashData("admin-refresh-token"u8)), now, now.AddDays(30), "test-admin-device");

            var role = AdminRole.Create($"Recovery_{Guid.NewGuid():N}", "Exceptional recovery evidence capture test role", false, now);
            var permission = AdminPermission.Create(
                ExceptionalRecoveryEvidenceCaptureService.RequiredPermission,
                "Capture privacy-minimized exceptional recovery evidence", now);
            var grant = AdminRolePermission.Grant(role.Id, permission.Code, now, admin.Id);
            var assignment = AdminAccountRole.AssignInitialBootstrap(admin.Id, role.Id, now);

            var recoveryCase = ExceptionalRecoveryCase.Submit(student.Id, "+989123456789", now);
            recoveryCase.StartReview(admin.Id, now.AddMinutes(1));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(student);
                setup.AdminAccounts.Add(admin);
                setup.AdminRoles.Add(role);
                setup.AdminPermissions.Add(permission);
                setup.AdminRolePermissions.Add(grant);
                setup.AdminAccountRoles.Add(assignment);
                setup.AdminSessions.Add(adminSession);
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                await setup.SaveChangesAsync();
            }

            var keyId = "recovery-capture-test-v1";
            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StudentSecurity:ExceptionalRecoveryEvidence:ActiveKeyId"] = keyId,
                [$"StudentSecurity:ExceptionalRecoveryEvidence:Keys:{keyId}"] = key
            }).Build();
            var fixedTime = new FixedTimeProvider(now.AddMinutes(2));

            await using (var db = new EduPlatformDbContext(options))
            {
                var authorization = new AdminAuthorizationService(new AdminAuthorizationRepository(db), fixedTime);
                var repository = new ExceptionalRecoveryEvidenceCaptureRepository(
                    db,
                    new AdminIdentityTransaction(db),
                    authorization,
                    new ExceptionalRecoveryEvidenceSource(db),
                    new ExceptionalRecoveryEvidenceProtector(configuration),
                    fixedTime);

                var first = await repository.CaptureAsync(
                    recoveryCase.Id, admin.Id, adminSession.Id, "capture-test-first", CancellationToken.None);

                Assert.Equal(ExceptionalRecoveryEvidenceCaptureStatus.Captured, first.Status);
                Assert.Equal(4, first.EvidenceRecordsStored);
                Assert.Empty(first.ValidationIssues);

                var stored = await db.ExceptionalRecoveryEvidence.AsNoTracking()
                    .Where(x => x.CaseId == recoveryCase.Id).OrderBy(x => x.Category).ToListAsync();
                Assert.Equal(4, stored.Count);
                Assert.Equal(
                    new[] { RecoveryEvidenceCategory.PaymentLedger, RecoveryEvidenceCategory.PurchaseRecord,
                        RecoveryEvidenceCategory.SessionHistory, RecoveryEvidenceCategory.SecurityEvent },
                    stored.Select(x => x.Category).ToArray());

                var protector = new ExceptionalRecoveryEvidenceProtector(configuration);
                foreach (var evidence in stored)
                {
                    Assert.Null(evidence.DeletedAt);
                    Assert.Equal(keyId, evidence.EncryptionKeyId);
                    Assert.Equal(32, evidence.Sha256Digest.Length);
                    var plaintext = protector.Unprotect(
                        evidence.EncryptionKeyId, evidence.CaseId, evidence.Category,
                        evidence.SourceType, evidence.SourceRecordId, evidence.CapturedAt,
                        evidence.EncryptedSnapshot, evidence.Nonce, evidence.AuthenticationTag);
                    Assert.Equal(evidence.Sha256Digest, SHA256.HashData(plaintext));
                    Assert.DoesNotContain("+989123456789", System.Text.Encoding.UTF8.GetString(plaintext), StringComparison.Ordinal);
                    Assert.DoesNotContain("admin-refresh-token", System.Text.Encoding.UTF8.GetString(plaintext), StringComparison.Ordinal);
                }

                var firstAudit = await db.ExceptionalRecoveryEvidenceAccess.AsNoTracking()
                    .SingleAsync(x => x.CaseId == recoveryCase.Id);
                Assert.Equal(RecoveryEvidenceAction.Capture, firstAudit.Action);
                Assert.True(firstAudit.Succeeded);
                Assert.Equal(admin.Id, firstAudit.ActorAdminAccountId);

                var second = await repository.CaptureAsync(
                    recoveryCase.Id, admin.Id, adminSession.Id, "capture-test-duplicate", CancellationToken.None);
                Assert.Equal(ExceptionalRecoveryEvidenceCaptureStatus.AlreadyCaptured, second.Status);
                Assert.Equal(0, second.EvidenceRecordsStored);
                Assert.Equal(4, await db.ExceptionalRecoveryEvidence.CountAsync(x => x.CaseId == recoveryCase.Id));
                Assert.Equal(2, await db.ExceptionalRecoveryEvidenceAccess.CountAsync(x => x.CaseId == recoveryCase.Id));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task ConcurrentCaptureRequestsCreateOneEvidenceSetAndAuditBothAttempts()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformRecoveryCaptureRace_{Guid.NewGuid():N}";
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
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
            var student = StudentAccount.Create(
                "+989" + Random.Shared.NextInt64(100000000, 999999999), now);
            student.VerifyPhone();

            var admin = AdminAccount.Create($"recoveryrace{Guid.NewGuid():N}", "test-password-hash", now);
            admin.SetPendingTotpSecret("encrypted-test-totp", now);
            admin.EnableTotp(now, 100);
            var adminSession = AdminSession.Create(
                admin.Id,
                Convert.ToHexString(SHA256.HashData("admin-refresh-token"u8)),
                now,
                now.AddDays(30),
                "test-admin-device");

            var role = AdminRole.Create(
                $"RecoveryRace_{Guid.NewGuid():N}", "Exceptional recovery capture race test role", false, now);
            var permission = AdminPermission.Create(
                ExceptionalRecoveryEvidenceCaptureService.RequiredPermission,
                "Capture privacy-minimized exceptional recovery evidence", now);
            var grant = AdminRolePermission.Grant(role.Id, permission.Code, now, admin.Id);
            var assignment = AdminAccountRole.AssignInitialBootstrap(admin.Id, role.Id, now);
            var recoveryCase = ExceptionalRecoveryCase.Submit(student.Id, "+989876543210", now);
            recoveryCase.StartReview(admin.Id, now.AddMinutes(1));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(student);
                setup.AdminAccounts.Add(admin);
                setup.AdminRoles.Add(role);
                setup.AdminPermissions.Add(permission);
                setup.AdminRolePermissions.Add(grant);
                setup.AdminAccountRoles.Add(assignment);
                setup.AdminSessions.Add(adminSession);
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                await setup.SaveChangesAsync();
            }

            var keyId = "recovery-capture-race-test-v1";
            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StudentSecurity:ExceptionalRecoveryEvidence:ActiveKeyId"] = keyId,
                [$"StudentSecurity:ExceptionalRecoveryEvidence:Keys:{keyId}"] = key
            }).Build();
            var fixedTime = new FixedTimeProvider(now.AddMinutes(2));

            async Task<ExceptionalRecoveryEvidenceCaptureResult> CaptureAsync(string correlationId)
            {
                await using var db = new EduPlatformDbContext(options);
                var authorization = new AdminAuthorizationService(new AdminAuthorizationRepository(db), fixedTime);
                var repository = new ExceptionalRecoveryEvidenceCaptureRepository(
                    db,
                    new AdminIdentityTransaction(db),
                    authorization,
                    new ExceptionalRecoveryEvidenceSource(db),
                    new ExceptionalRecoveryEvidenceProtector(configuration),
                    fixedTime);

                return await repository.CaptureAsync(
                    recoveryCase.Id, admin.Id, adminSession.Id, correlationId, CancellationToken.None);
            }

            var results = await Task.WhenAll(
                CaptureAsync("capture-race-first"),
                CaptureAsync("capture-race-second"));

            Assert.Single(results, x => x.Status == ExceptionalRecoveryEvidenceCaptureStatus.Captured);
            Assert.Single(results, x => x.Status == ExceptionalRecoveryEvidenceCaptureStatus.AlreadyCaptured);
            Assert.Equal(4, results.Sum(x => x.EvidenceRecordsStored));

            await using (var verify = new EduPlatformDbContext(options))
            {
                Assert.Equal(4, await verify.ExceptionalRecoveryEvidence.CountAsync(x => x.CaseId == recoveryCase.Id));
                Assert.Equal(2, await verify.ExceptionalRecoveryEvidenceAccess.CountAsync(x => x.CaseId == recoveryCase.Id));
                Assert.All(
                    await verify.ExceptionalRecoveryEvidenceAccess.AsNoTracking()
                        .Where(x => x.CaseId == recoveryCase.Id).ToListAsync(),
                    audit => Assert.True(audit.Succeeded));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

}
