using System.Data.Common;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentSessionRevocationSqlServerTests
{
    private sealed class RejectTransactionCommitInterceptor : DbTransactionInterceptor
    {
        public override Task TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated failure immediately before transaction commit.");
    }

    [Fact]
    public Task SingleSessionRevocationRollsBackWhenAuditTransactionCannotCommit() =>
        AssertRevocationRollsBackAsync(revokeFamily: false);

    [Fact]
    public Task TokenFamilyRevocationRollsBackWhenAuditTransactionCannotCommit() =>
        AssertRevocationRollsBackAsync(revokeFamily: true);

    private static async Task AssertRevocationRollsBackAsync(bool revokeFamily)
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformSessionRevoke_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var plainOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(
                account.Id,
                new string('a', 64),
                now.AddMinutes(-1),
                now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectTransactionCommitInterceptor())
                .Options;

            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var audit = SecurityAuditEvent.Create(
                    now,
                    revokeFamily ? "session.family.revoked.test" : "session.revoked.test",
                    account.Id,
                    session.Id,
                    "success",
                    "student");
                var repository = new StudentSessionRepository(context);

                if (revokeFamily)
                {
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        repository.RevokeTokenFamilyAndAuditAsync(
                            session.TokenFamilyId, now, audit, CancellationToken.None));
                }
                else
                {
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        repository.RevokeAndAuditAsync(session.Id, now, audit, CancellationToken.None));
                }
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                var persisted = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);
                Assert.Null(persisted.RevokedAt);
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == auditEventType(revokeFamily)));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }

        static string auditEventType(bool family) =>
            family ? "session.family.revoked.test" : "session.revoked.test";
    }
}
