using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryEvidenceRetentionSqlServerTests
{
    [Fact]
    public async Task RetentionErasesOnlyDueUnheldEvidenceAndWritesOneSystemAuditPerEvidence()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformEvidenceRetention_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var reviewer = CreateActiveAdmin("retention-reviewer", now);
            var approver = CreateActiveAdmin("retention-approver", now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.AdminAccounts.AddRange(reviewer, approver);
                setup.StudentAccounts.Add(student);
                await setup.SaveChangesAsync();
            }

            var dueCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-6));
            var heldCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-6).AddMinutes(1));
            var futureCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-4));
            var dueEvidence = CreateEvidence(dueCase.Id, now.AddYears(-6));
            var heldEvidence = CreateEvidence(heldCase.Id, now.AddYears(-6));
            var futureEvidence = CreateEvidence(futureCase.Id, now.AddYears(-4));

            await using (var setup = new EduPlatformDbContext(options))
            {
                setup.ExceptionalRecoveryCases.AddRange(dueCase, heldCase, futureCase);
                setup.ExceptionalRecoveryEvidence.AddRange(dueEvidence, heldEvidence, futureEvidence);
                await setup.SaveChangesAsync();
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var transaction = new AdminIdentityTransaction(db);
                var holdRepository = new ExceptionalRecoveryLegalHoldRepository(db, transaction);
                var holdService = new ExceptionalRecoveryLegalHoldService(holdRepository);
                Assert.True(await holdService.PlaceAsync(
                    heldCase.Id, reviewer.Id, "retention-test-hold", now.AddMinutes(-1)));
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var retention = new ExceptionalRecoveryEvidenceRetentionService(db, TimeProvider.System);
                Assert.Equal(1, await retention.ProcessBatchAsync());
                Assert.Equal(0, await retention.ProcessBatchAsync());
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var erased = await verify.ExceptionalRecoveryEvidence.AsNoTracking()
                    .SingleAsync(x => x.Id == dueEvidence.Id);
                Assert.NotNull(erased.DeletedAt);
                Assert.Empty(erased.Sha256Digest);
                Assert.Empty(erased.EncryptedSnapshot);
                Assert.Empty(erased.Nonce);
                Assert.Empty(erased.AuthenticationTag);
                Assert.Equal(string.Empty, erased.EncryptionKeyId);

                var stillHeld = await verify.ExceptionalRecoveryEvidence.AsNoTracking()
                    .SingleAsync(x => x.Id == heldEvidence.Id);
                var stillFuture = await verify.ExceptionalRecoveryEvidence.AsNoTracking()
                    .SingleAsync(x => x.Id == futureEvidence.Id);
                Assert.Null(stillHeld.DeletedAt);
                Assert.Null(stillFuture.DeletedAt);

                var singleAudit = Assert.Single(await verify.ExceptionalRecoveryEvidenceAccess.AsNoTracking()
                    .Where(x => x.EvidenceId == dueEvidence.Id).ToListAsync());
                Assert.True(singleAudit.IsSystemActor);
                Assert.Null(singleAudit.ActorAdminAccountId);
                Assert.Equal(RecoveryEvidenceAction.Delete, singleAudit.Action);
                Assert.True(singleAudit.Succeeded);
                Assert.Empty(await verify.ExceptionalRecoveryEvidenceAccess.AsNoTracking()
                    .Where(x => x.EvidenceId == heldEvidence.Id || x.EvidenceId == futureEvidence.Id)
                    .ToListAsync());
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
    public async Task RetentionBatchNeverErasesMoreThanOneHundredEvidenceRowsFromOneCase()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformEvidenceRetentionBatch_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var reviewer = CreateActiveAdmin("batch-reviewer", now);
            var approver = CreateActiveAdmin("batch-approver", now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();
            var recoveryCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-6));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.AdminAccounts.AddRange(reviewer, approver);
                setup.StudentAccounts.Add(student);
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                setup.ExceptionalRecoveryEvidence.AddRange(
                    Enumerable.Range(0, ExceptionalRecoveryEvidenceRetentionService.BatchSize + 1)
                        .Select(_ => CreateEvidence(recoveryCase.Id, now.AddYears(-6))));
                await setup.SaveChangesAsync();
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var retention = new ExceptionalRecoveryEvidenceRetentionService(db, TimeProvider.System);
                Assert.Equal(ExceptionalRecoveryEvidenceRetentionService.BatchSize, await retention.ProcessBatchAsync());
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                Assert.Equal(ExceptionalRecoveryEvidenceRetentionService.BatchSize,
                    await verify.ExceptionalRecoveryEvidence.CountAsync(x => x.DeletedAt != null));
                Assert.Equal(ExceptionalRecoveryEvidenceRetentionService.BatchSize,
                    await verify.ExceptionalRecoveryEvidenceAccess.CountAsync());
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var retention = new ExceptionalRecoveryEvidenceRetentionService(db, TimeProvider.System);
                Assert.Equal(1, await retention.ProcessBatchAsync());
                Assert.Equal(0, await retention.ProcessBatchAsync());
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                Assert.Equal(ExceptionalRecoveryEvidenceRetentionService.BatchSize + 1,
                    await verify.ExceptionalRecoveryEvidence.CountAsync(x => x.DeletedAt != null));
                Assert.Equal(ExceptionalRecoveryEvidenceRetentionService.BatchSize + 1,
                    await verify.ExceptionalRecoveryEvidenceAccess.CountAsync());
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
    public async Task RetentionRollsBackEvidenceErasureWhenAuditInsertFails()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformEvidenceRetentionRollback_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var reviewer = CreateActiveAdmin("rollback-reviewer", now);
            var approver = CreateActiveAdmin("rollback-approver", now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();
            var recoveryCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-6));
            var evidence = CreateEvidence(recoveryCase.Id, now.AddYears(-6));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.AdminAccounts.AddRange(reviewer, approver);
                setup.StudentAccounts.Add(student);
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                setup.ExceptionalRecoveryEvidence.Add(evidence);
                await setup.SaveChangesAsync();
            }

            await using (var connection = new SqlConnection(databaseBuilder.ConnectionString))
            {
                await connection.OpenAsync();
                await using var trigger = connection.CreateCommand();
                trigger.CommandText = """
                    CREATE TRIGGER [identity].[TR_TestRejectRetentionAudit]
                    ON [identity].[ExceptionalRecoveryEvidenceAccess]
                    AFTER INSERT
                    AS
                    BEGIN
                        THROW 51000, 'Injected retention audit failure.', 1;
                    END;
                    """;
                await trigger.ExecuteNonQueryAsync();
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var retention = new ExceptionalRecoveryEvidenceRetentionService(db, TimeProvider.System);
                await Assert.ThrowsAsync<DbUpdateException>(() => retention.ProcessBatchAsync());
            }

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persistedEvidence = await verify.ExceptionalRecoveryEvidence.AsNoTracking()
                    .SingleAsync(x => x.Id == evidence.Id);
                Assert.Null(persistedEvidence.DeletedAt);
                Assert.NotEmpty(persistedEvidence.EncryptedSnapshot);
                Assert.Empty(await verify.ExceptionalRecoveryEvidenceAccess.AsNoTracking().ToListAsync());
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
    public async Task LegalHoldAndRetentionSerializeSoAnAcceptedHoldCannotFollowErasure()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformEvidenceRetentionRace_{Guid.NewGuid():N}";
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
            var now = DateTimeOffset.UtcNow;
            var reviewer = CreateActiveAdmin("race-reviewer", now);
            var approver = CreateActiveAdmin("race-approver", now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();
            var recoveryCase = CreateClosedCase(student.Id, reviewer.Id, approver.Id, now.AddYears(-6));
            var evidence = CreateEvidence(recoveryCase.Id, now.AddYears(-6));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.AdminAccounts.AddRange(reviewer, approver);
                setup.StudentAccounts.Add(student);
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                setup.ExceptionalRecoveryEvidence.Add(evidence);
                await setup.SaveChangesAsync();
            }

            async Task<int> RunRetentionAsync()
            {
                await using var db = new EduPlatformDbContext(options);
                return await new ExceptionalRecoveryEvidenceRetentionService(db, TimeProvider.System).ProcessBatchAsync();
            }

            async Task<bool> PlaceHoldAsync()
            {
                await using var db = new EduPlatformDbContext(options);
                var repository = new ExceptionalRecoveryLegalHoldRepository(db, new AdminIdentityTransaction(db));
                return await new ExceptionalRecoveryLegalHoldService(repository).PlaceAsync(
                    recoveryCase.Id, reviewer.Id, "race-legal-hold", now);
            }

            await Task.WhenAll(Task.Run(RunRetentionAsync), Task.Run(PlaceHoldAsync));

            await using (var verify = new EduPlatformDbContext(options))
            {
                var state = await verify.ExceptionalRecoveryCases.AsNoTracking()
                    .SingleAsync(x => x.Id == recoveryCase.Id);
                var persistedEvidence = await verify.ExceptionalRecoveryEvidence.AsNoTracking()
                    .SingleAsync(x => x.Id == evidence.Id);
                if (state.IsUnderLegalHold)
                    Assert.Null(persistedEvidence.DeletedAt);
                else
                    Assert.NotNull(persistedEvidence.DeletedAt);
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

    private static AdminAccount CreateActiveAdmin(string prefix, DateTimeOffset now)
    {
        var admin = AdminAccount.Create($"{prefix}-{Guid.NewGuid():N}", "integration-test-hash", now);
        admin.SetPendingTotpSecret("encrypted-integration-test-secret", now);
        admin.EnableTotp(now, acceptedTimeStep: 1);
        return admin;
    }

    private static ExceptionalRecoveryCase CreateClosedCase(
        Guid studentAccountId, Guid reviewerId, Guid approverId, DateTimeOffset submittedAt)
    {
        var recoveryCase = ExceptionalRecoveryCase.Submit(studentAccountId, "+989111111111", submittedAt);
        recoveryCase.StartReview(reviewerId, submittedAt.AddSeconds(1));
        recoveryCase.RecordReview("evidence-verified");
        recoveryCase.Decide(approverId, "approve", submittedAt.AddSeconds(2));
        recoveryCase.Complete(submittedAt.AddSeconds(3));
        return recoveryCase;
    }

    private static ExceptionalRecoveryEvidence CreateEvidence(Guid caseId, DateTimeOffset capturedAt) =>
        ExceptionalRecoveryEvidence.Create(
            caseId,
            RecoveryEvidenceCategory.PaymentLedger,
            "payment",
            $"record-{Guid.NewGuid():N}",
            capturedAt,
            new byte[32],
            [1, 2, 3, 4, 5],
            new byte[12],
            new byte[16],
            "integration-key");
}
