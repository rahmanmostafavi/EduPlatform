using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentPhoneChangeSqlServerTests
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
    public async Task PhoneChangeAndSessionRevocationRollBackWhenAuditCannotBePersisted()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChange_{Guid.NewGuid():N}";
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
            const string currentPhone = "+989123456789";
            const string newPhone = "+989123456780";
            var account = StudentAccount.Create(currentPhone, now.AddDays(-1));
            account.VerifyPhone();
            var session = StudentSession.Create(
                account.Id, new string('b', 64), now.AddMinutes(-1), now.AddDays(30));

            await using (var setup = new EduPlatformDbContext(plainOptions))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.Add(session);
                await setup.SaveChangesAsync();
            }

            var failingOptions = new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .AddInterceptors(new RejectAuditSaveInterceptor())
                .Options;

            await using (var context = new EduPlatformDbContext(failingOptions))
            {
                var repository = new StudentAccountRepository(context);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    repository.ChangePhoneNumberAndRevokeSessionsAsync(
                        account.Id, currentPhone, newPhone, now,
                        _ => Task.FromResult(true), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(plainOptions))
            {
                var persistedAccount = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var persistedSession = await verification.StudentSessions.AsNoTracking()
                    .SingleAsync(x => x.Id == session.Id);

                Assert.Equal(currentPhone, persistedAccount.PhoneNumberE164);
                Assert.Null(persistedSession.RevokedAt);
                Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                    .CountAsync(x => x.EventType == "student.phone.changed"));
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
    [Fact]
    public async Task SuccessfulPhoneChangeAtomicallyUpdatesAccountRevokesEverySessionAndAudits()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPhoneChangeSuccess_{Guid.NewGuid():N}";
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
            var now = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
            const string currentPhone = "+989123456789";
            const string newPhone = "+989123456780";
            var account = StudentAccount.Create(currentPhone, now.AddDays(-1));
            account.VerifyPhone();
            var firstSession = StudentSession.Create(
                account.Id, new string('a', 64), now.AddMinutes(-2), now.AddDays(30), "Android");
            var secondSession = StudentSession.Create(
                account.Id, new string('b', 64), now.AddMinutes(-1), now.AddDays(30), "Tablet");

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.Add(account);
                setup.StudentSessions.AddRange(firstSession, secondSession);
                await setup.SaveChangesAsync();
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var repository = new StudentAccountRepository(context);
                Assert.True(await repository.ChangePhoneNumberAndRevokeSessionsAsync(
                    account.Id, currentPhone, newPhone, now,
                    _ => Task.FromResult(true), CancellationToken.None));
            }

            await using (var verification = new EduPlatformDbContext(options))
            {
                var persistedAccount = await verification.StudentAccounts.AsNoTracking()
                    .SingleAsync(x => x.Id == account.Id);
                var persistedSessions = await verification.StudentSessions.AsNoTracking()
                    .Where(x => x.StudentAccountId == account.Id)
                    .OrderBy(x => x.DeviceLabel)
                    .ToListAsync();
                var audit = await verification.SecurityAuditEvents.AsNoTracking()
                    .SingleAsync(x => x.EventType == "student.phone.changed" && x.AccountId == account.Id);

                Assert.Equal(newPhone, persistedAccount.PhoneNumberE164);
                Assert.Equal(2, persistedSessions.Count);
                Assert.All(persistedSessions, session => Assert.Equal(now, session.RevokedAt));
                Assert.Equal("success", audit.Outcome);
                Assert.Equal("student", audit.Source);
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
