using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryLegalHoldHistorySqlServerTests
{
    [Fact]
    public async Task MigrationCreatesAppendOnlyLegalHoldHistoryWithValidForeignKeys()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformLegalHold_{Guid.NewGuid():N}";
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
            var admin = AdminAccount.Create($"legalhold-{Guid.NewGuid():N}", "integration-test-hash", now);
            var student = StudentAccount.Create($"+989{Random.Shared.NextInt64(100000000, 999999999)}", now);
            student.VerifyPhone();
            var recoveryCase = ExceptionalRecoveryCase.Submit(student.Id, "+989111111111", now);

            await using (var context = new EduPlatformDbContext(options))
            {
                await context.Database.MigrateAsync();
                var applied = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("202701010007_AddExceptionalRecoveryStorage", applied);
                Assert.Contains("202701010008_AddExceptionalRecoveryLegalHoldHistory", applied);

                context.AdminAccounts.Add(admin);
                context.StudentAccounts.Add(student);
                await context.SaveChangesAsync();
                context.ExceptionalRecoveryCases.Add(recoveryCase);
                await context.SaveChangesAsync();

                var placed = ExceptionalRecoveryLegalHoldEvent.Place(
                    recoveryCase.Id, admin.Id, "court-order-2027-001", now.AddMinutes(1));
                var released = ExceptionalRecoveryLegalHoldEvent.Release(
                    recoveryCase.Id, admin.Id, now.AddMinutes(2));
                context.ExceptionalRecoveryLegalHoldEvents.AddRange(placed, released);
                await context.SaveChangesAsync();

                var persisted = await context.ExceptionalRecoveryLegalHoldEvents.AsNoTracking()
                    .Where(x => x.CaseId == recoveryCase.Id).OrderBy(x => x.OccurredAt).ToListAsync();
                Assert.Equal(2, persisted.Count);
                Assert.Equal(ExceptionalRecoveryLegalHoldAction.Placed, persisted[0].Action);
                Assert.Equal("court-order-2027-001", persisted[0].Reference);
                Assert.Equal(ExceptionalRecoveryLegalHoldAction.Released, persisted[1].Action);
                Assert.Null(persisted[1].Reference);

                await Assert.ThrowsAsync<SqlException>(() => context.Database.ExecuteSqlRawAsync(
                    "UPDATE [identity].[ExceptionalRecoveryLegalHoldEvents] SET [Reference] = N'tampered' WHERE [Id] = {0}",
                    placed.Id));
                await Assert.ThrowsAsync<SqlException>(() => context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM [identity].[ExceptionalRecoveryLegalHoldEvents] WHERE [Id] = {0}",
                    released.Id));

                Assert.Equal(2, await context.ExceptionalRecoveryLegalHoldEvents.AsNoTracking()
                    .CountAsync(x => x.CaseId == recoveryCase.Id));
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
