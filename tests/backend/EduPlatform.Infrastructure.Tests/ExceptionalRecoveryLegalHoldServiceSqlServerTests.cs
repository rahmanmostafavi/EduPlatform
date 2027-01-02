using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryLegalHoldServiceSqlServerTests
{
    [Fact]
    public async Task LegalHoldTransitionsAreAtomicAuthorizedOrderedAndConcurrencySafe()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformLegalHoldService_{Guid.NewGuid():N}";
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
            var reviewer = CreateActiveAdmin("reviewer", now);
            var approver = CreateActiveAdmin("approver", now);
            var inactiveAdmin = AdminAccount.Create($"inactive-{Guid.NewGuid():N}", "integration-test-hash", now);
            inactiveAdmin.Disable(now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.AdminAccounts.AddRange(reviewer, approver, inactiveAdmin);
                setup.StudentAccounts.Add(student);
                await setup.SaveChangesAsync();
            }

            var closedCase = CreateClosedApprovedCase(student.Id, reviewer.Id, approver.Id, now);
            var concurrentCase = CreateClosedApprovedCase(student.Id, reviewer.Id, approver.Id, now.AddSeconds(1));
            await using (var setup = new EduPlatformDbContext(options))
            {
                setup.ExceptionalRecoveryCases.AddRange(closedCase, concurrentCase);
                await setup.SaveChangesAsync();
            }

            var placeAt = now.AddMinutes(1);
            await using (var db = new EduPlatformDbContext(options))
            {
                var service = CreateService(db);
                Assert.True(await service.PlaceAsync(closedCase.Id, reviewer.Id, "legal-basis-001", placeAt));
                Assert.False(await service.PlaceAsync(closedCase.Id, reviewer.Id, "duplicate-place", placeAt.AddSeconds(1)));
                Assert.False(await service.PlaceAsync(closedCase.Id, inactiveAdmin.Id, "inactive-admin", placeAt.AddSeconds(2)));

                var held = await db.ExceptionalRecoveryCases.AsNoTracking().SingleAsync(x => x.Id == closedCase.Id);
                Assert.True(held.IsUnderLegalHold);
                Assert.Equal("legal-basis-001", held.LegalHoldReference);
                Assert.Equal(placeAt, held.LegalHoldPlacedAt);
                Assert.Equal(1, await db.ExceptionalRecoveryLegalHoldEvents.CountAsync(x => x.CaseId == closedCase.Id));

                Assert.True(await service.ReleaseAsync(closedCase.Id, approver.Id, placeAt.AddMinutes(1)));
                Assert.False(await service.ReleaseAsync(closedCase.Id, approver.Id, placeAt.AddMinutes(2)));
                Assert.False(await service.PlaceAsync(closedCase.Id, reviewer.Id, "out-of-order", placeAt.AddSeconds(30)));

                var released = await db.ExceptionalRecoveryCases.AsNoTracking().SingleAsync(x => x.Id == closedCase.Id);
                Assert.False(released.IsUnderLegalHold);
                Assert.Equal(placeAt.AddMinutes(1), released.LegalHoldReleasedAt);
                Assert.Equal(now.AddSeconds(3).AddYears(5), released.RetentionDeadline);
                var history = await db.ExceptionalRecoveryLegalHoldEvents.AsNoTracking()
                    .Where(x => x.CaseId == closedCase.Id).OrderBy(x => x.OccurredAt).ToListAsync();
                Assert.Equal(2, history.Count);
                Assert.Equal(ExceptionalRecoveryLegalHoldAction.Placed, history[0].Action);
                Assert.Equal(ExceptionalRecoveryLegalHoldAction.Released, history[1].Action);
            }

            async Task<bool> ConcurrentPlaceAsync()
            {
                await using var db = new EduPlatformDbContext(options);
                return await CreateService(db).PlaceAsync(
                    concurrentCase.Id, reviewer.Id, "concurrent-legal-basis", now.AddMinutes(3));
            }

            var concurrentResults = await Task.WhenAll(ConcurrentPlaceAsync(), ConcurrentPlaceAsync());
            Assert.Single(concurrentResults.Where(x => x));
            await using (var verify = new EduPlatformDbContext(options))
            {
                var persisted = await verify.ExceptionalRecoveryLegalHoldEvents.AsNoTracking()
                    .Where(x => x.CaseId == concurrentCase.Id).ToListAsync();
                Assert.Single(persisted);
                var state = await verify.ExceptionalRecoveryCases.AsNoTracking()
                    .SingleAsync(x => x.Id == concurrentCase.Id);
                Assert.True(state.IsUnderLegalHold);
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

    private static ExceptionalRecoveryLegalHoldService CreateService(EduPlatformDbContext db)
    {
        var transaction = new AdminIdentityTransaction(db);
        var repository = new ExceptionalRecoveryLegalHoldRepository(db, transaction);
        return new ExceptionalRecoveryLegalHoldService(repository);
    }

    private static AdminAccount CreateActiveAdmin(string prefix, DateTimeOffset now)
    {
        var admin = AdminAccount.Create($"{prefix}-{Guid.NewGuid():N}", "integration-test-hash", now);
        admin.SetPendingTotpSecret("encrypted-integration-test-secret", now);
        admin.EnableTotp(now, acceptedTimeStep: 1);
        return admin;
    }

    private static ExceptionalRecoveryCase CreateClosedApprovedCase(
        Guid studentAccountId, Guid reviewerId, Guid approverId, DateTimeOffset submittedAt)
    {
        var recoveryCase = ExceptionalRecoveryCase.Submit(studentAccountId, "+989111111111", submittedAt);
        recoveryCase.StartReview(reviewerId, submittedAt.AddSeconds(1));
        recoveryCase.RecordReview("evidence-verified");
        recoveryCase.Decide(approverId, "approve", submittedAt.AddSeconds(2));
        recoveryCase.Complete(submittedAt.AddSeconds(3));
        return recoveryCase;
    }
}
