using System.Security.Cryptography;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryEvidenceSourceSqlServerTests
{
    [Fact]
    public async Task SourceScopesByCaseAccountMinimizesSessionAndSecurityDataAndDoesNotMutate()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = "EduPlatformRecoverySource_" + Guid.NewGuid().ToString("N");
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = "CREATE DATABASE [" + databaseName + "]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = DateTimeOffset.UtcNow;
            var owner = CreateStudent(now);
            var other = CreateStudent(now);
            var recoveryCase = ExceptionalRecoveryCase.Submit(owner.Id, "+989111111111", now);
            var ownerSession = StudentSession.Create(owner.Id, Hash("owner-refresh-token"), now,
                now.AddDays(30), "Owner private device label");
            var otherSession = StudentSession.Create(other.Id, Hash("other-refresh-token"), now,
                now.AddDays(30), "Other account device");
            var ownerEvent = SecurityAuditEvent.Create(now, "student.session.created", owner.Id,
                ownerSession.Id, "success", "student-api");
            var otherEvent = SecurityAuditEvent.Create(now, "student.session.created", other.Id,
                otherSession.Id, "success", "student-api");

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.AddRange(owner, other);
                await setup.SaveChangesAsync();
                setup.ExceptionalRecoveryCases.Add(recoveryCase);
                setup.StudentSessions.AddRange(ownerSession, otherSession);
                setup.SecurityAuditEvents.AddRange(ownerEvent, otherEvent);
                await setup.SaveChangesAsync();
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var source = new ExceptionalRecoveryEvidenceSource(db);
                var snapshot = await source.ReadForCaseAsync(recoveryCase.Id, CancellationToken.None);

                Assert.NotNull(snapshot);
                Assert.Equal(recoveryCase.Id, snapshot.CaseId);
                Assert.Equal(owner.Id, snapshot.StudentAccountId);
                Assert.Empty(snapshot.Purchases);
                Assert.Empty(snapshot.PaymentAttempts);
                Assert.Empty(snapshot.RevenueLedger);

                var session = Assert.Single(snapshot.Sessions);
                Assert.Equal(ownerSession.Id, session.SessionId);
                Assert.True(session.HasDeviceLabel);
                Assert.Equal(ownerSession.CreatedAt, session.CreatedAt);
                Assert.Equal(ownerSession.LastActivityAt, session.LastActivityAt);
                Assert.Equal(ownerSession.RefreshTokenExpiresAt, session.RefreshTokenExpiresAt);
                Assert.Null(session.RevokedAt);

                var securityEvent = Assert.Single(snapshot.SecurityEvents);
                Assert.Equal(ownerEvent.Id, securityEvent.EventId);
                Assert.Equal("student.session.created", securityEvent.EventType);
                Assert.Equal("success", securityEvent.Outcome);

                var serialized = System.Text.Json.JsonSerializer.Serialize(snapshot);
                Assert.DoesNotContain("Owner private device label", serialized, StringComparison.Ordinal);
                Assert.DoesNotContain(ownerSession.RefreshTokenHash, serialized, StringComparison.Ordinal);

                Assert.Null(await source.ReadForCaseAsync(Guid.NewGuid(), CancellationToken.None));
                Assert.Empty(db.ChangeTracker.Entries());

                var persistedSession = await db.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == ownerSession.Id);
                Assert.Equal(ownerSession.LastActivityAt, persistedSession.LastActivityAt);
                Assert.Equal(ownerSession.RefreshTokenHash, persistedSession.RefreshTokenHash);
                Assert.Equal(2, await db.StudentSessions.CountAsync());
                Assert.Equal(2, await db.SecurityAuditEvents.CountAsync());
                var persistedCase = await db.ExceptionalRecoveryCases.AsNoTracking()
                    .SingleAsync(x => x.Id == recoveryCase.Id);
                Assert.Equal(ExceptionalRecoveryStatus.Submitted, persistedCase.Status);
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = "ALTER DATABASE [" + databaseName + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + databaseName + "]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static StudentAccount CreateStudent(DateTimeOffset now)
    {
        var student = StudentAccount.Create(
            "+989" + Random.Shared.NextInt64(100000000, 999999999), now);
        student.VerifyPhone();
        return student;
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
}
