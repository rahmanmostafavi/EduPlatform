using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentSessionCreationSqlServerTests
{
    private sealed class RejectAuditSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<SecurityAuditEvent>()
                .Any(entry => entry.State == EntityState.Added) == true)
            {
                throw new InvalidOperationException("Simulated security-audit persistence failure.");
            }

            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task SessionCreationRollsBackWhenSecurityAuditCannotBePersisted()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformSessionCreate_{Guid.NewGuid():N}";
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

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                await setup.SaveChangesAsync();
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;

            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var session = StudentSession.Create(account.Id, new string('A', 64), now, now.AddDays(30));
                var audit = SecurityAuditEvent.Create(now, "session.created", account.Id, session.Id, "success", "student");
                var repository = new StudentSessionRepository(context);

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.AddWithinDeviceLimitAndAuditAsync(
                        session, audit, 2, now, TimeSpan.FromDays(30), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                Assert.Equal(0, await verification.StudentSessions.AsNoTracking().CountAsync());
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "session.created"));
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
    }
}
