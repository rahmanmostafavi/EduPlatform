using System.Text.RegularExpressions;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentAccountDeletionSqlServerTests
{
    private const string Purpose = "student-account-deletion";
    private const string Phone = "+989123456789";
    private static readonly byte[] HmacKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

    [Fact]
    public async Task DeletionAtomicallyConsumesOtpMarksAccountDeletedRevokesSessionsAndAudits()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var now = DateTimeOffset.UtcNow;
        var account = StudentAccount.Create(Phone, now.AddDays(-1));
        account.VerifyPhone();
        var session1 = StudentSession.Create(account.Id, new string('a', 64), now.AddMinutes(-2), now.AddDays(30), "Android");
        var session2 = StudentSession.Create(account.Id, new string('b', 64), now.AddMinutes(-1), now.AddDays(30), "Tablet");
        var delivery = new CapturingDelivery();

        await using (var setup = database.CreateContext())
        {
            setup.StudentAccounts.Add(account);
            setup.StudentSessions.AddRange(session1, session2);
            await setup.SaveChangesAsync();
            await new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, HmacKey)
                .RequestCodeAsync(Phone, Purpose, CancellationToken.None);
        }

        await using (var context = database.CreateContext())
        {
            var repository = new StudentAccountRepository(context);
            var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            Assert.True(await repository.ConfirmDeletionAsync(account.Id, Phone, now,
                token => otp.VerifyCodeAsync(Phone, delivery.Code, Purpose, token), CancellationToken.None));
        }

        await using (var verification = database.CreateContext())
        {
            var persistedAccount = await verification.StudentAccounts.AsNoTracking().SingleAsync(x => x.Id == account.Id);
            Assert.Equal(StudentAccountStatus.Deleted, persistedAccount.Status);
            Assert.Equal(now, persistedAccount.DeletedAt);

            var sessions = await verification.StudentSessions.AsNoTracking().Where(x => x.StudentAccountId == account.Id).ToListAsync();
            Assert.Equal(2, sessions.Count);
            Assert.All(sessions, session => Assert.Equal(now, session.RevokedAt));

            var audit = await verification.SecurityAuditEvents.AsNoTracking()
                .SingleAsync(x => x.EventType == "student.account.deleted" && x.AccountId == account.Id);
            Assert.Equal("success", audit.Outcome);
            Assert.Equal("student", audit.Source);

            var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync(x => x.PhoneNumberE164 == Phone);
            Assert.Equal(OtpChallengeStatus.Consumed, challenge.Status);
            Assert.All(challenge.CodeHash, value => Assert.Equal(0, value));
        }
    }

    [Fact]
    public async Task DeletionRollsBackAccountSessionsAndOtpWhenAuditInsertFails()
    {
        var connection = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var database = await TestDatabase.CreateAsync(connection);
        var now = DateTimeOffset.UtcNow;
        var account = StudentAccount.Create(Phone, now.AddDays(-1));
        account.VerifyPhone();
        var session = StudentSession.Create(account.Id, new string('c', 64), now.AddMinutes(-1), now.AddDays(30));
        var delivery = new CapturingDelivery();

        await using (var setup = database.CreateContext())
        {
            setup.StudentAccounts.Add(account);
            setup.StudentSessions.Add(session);
            await setup.SaveChangesAsync();
            await new SqlOneTimePasswordService(setup, delivery, TimeProvider.System, HmacKey)
                .RequestCodeAsync(Phone, Purpose, CancellationToken.None);
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER [identity].[TR_SecurityAuditEvents_RejectDeletion]
                ON [identity].[SecurityAuditEvents]
                AFTER INSERT
                AS
                BEGIN
                    IF EXISTS (SELECT 1 FROM inserted WHERE [EventType] = 'student.account.deleted')
                        THROW 51000, 'Simulated deletion audit persistence failure.', 1;
                END;
                """);
        }

        await using (var context = database.CreateContext())
        {
            var repository = new StudentAccountRepository(context);
            var otp = new SqlOneTimePasswordService(context, delivery, TimeProvider.System, HmacKey);
            await Assert.ThrowsAsync<DbUpdateException>(() => repository.ConfirmDeletionAsync(
                account.Id, Phone, now,
                token => otp.VerifyCodeAsync(Phone, delivery.Code, Purpose, token), CancellationToken.None));
        }

        await using (var verification = database.CreateContext())
        {
            var persistedAccount = await verification.StudentAccounts.AsNoTracking().SingleAsync(x => x.Id == account.Id);
            Assert.Equal(StudentAccountStatus.Active, persistedAccount.Status);
            Assert.Null(persistedAccount.DeletedAt);

            var persistedSession = await verification.StudentSessions.AsNoTracking().SingleAsync(x => x.Id == session.Id);
            Assert.Null(persistedSession.RevokedAt);

            Assert.Equal(0, await verification.SecurityAuditEvents.AsNoTracking()
                .CountAsync(x => x.EventType == "student.account.deleted"));

            var challenge = await verification.OtpChallenges.AsNoTracking().SingleAsync(x => x.PhoneNumberE164 == Phone);
            Assert.Equal(OtpChallengeStatus.Active, challenge.Status);
            Assert.Equal(0, challenge.Attempts);
        }
    }

    private sealed class CapturingDelivery : IOneTimePasswordDelivery
    {
        public string Code { get; private set; } = string.Empty;
        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            Code = code;
            return Task.CompletedTask;
        }
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly string _databaseName;
        private readonly string _masterConnectionString;
        private readonly string _databaseConnectionString;

        private TestDatabase(string databaseName, string masterConnectionString, string databaseConnectionString)
        {
            _databaseName = databaseName;
            _masterConnectionString = masterConnectionString;
            _databaseConnectionString = databaseConnectionString;
        }

        public static async Task<TestDatabase> CreateAsync(string baseConnectionString)
        {
            var name = $"EduPlatformAccountDeletion_{Guid.NewGuid():N}";
            var master = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
            await using (var connection = new SqlConnection(master.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"CREATE DATABASE [{name}]";
                await command.ExecuteNonQueryAsync();
            }

            var database = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = name };
            var result = new TestDatabase(name, master.ConnectionString, database.ConnectionString);
            await using (var context = result.CreateContext())
                await context.Database.MigrateAsync();
            await result.ApplyOfflineLicenseMigrationsAsync();
            return result;
        }


        private async Task ApplyOfflineLicenseMigrationsAsync()
        {
            var root = FindRepositoryRoot();
            var directory = Path.Combine(root, "backend", "database", "migrations");
            var scripts = new[]
            {
                "202612300001_InitialOfflineMediaLicenses.sql",
                "202612310001_BindOfflineLicensesToDeviceKeys.sql",
                "202612310002_OptimizeOfflineLicenseDeviceLimit.sql"
            };

            await using var connection = new SqlConnection(_databaseConnectionString);
            await connection.OpenAsync();
            foreach (var scriptName in scripts)
            {
                var script = await File.ReadAllTextAsync(Path.Combine(directory, scriptName));
                var batches = Regex.Split(script, @"^\\s*GO\\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                foreach (var batch in batches.Where(value => !string.IsNullOrWhiteSpace(value)))
                {
                    await using var command = connection.CreateCommand();
                    command.CommandText = batch;
                    command.CommandTimeout = 60;
                    await command.ExecuteNonQueryAsync();
                }
            }
        }

        private static string FindRepositoryRoot()
        {
            for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
                 directory is not null;
                 directory = directory.Parent)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "backend", "database", "migrations")))
                    return directory.FullName;
            }

            throw new DirectoryNotFoundException("Could not locate backend/database/migrations.");
        }

        public EduPlatformDbContext CreateContext() =>
            new(new DbContextOptionsBuilder<EduPlatformDbContext>()
                .UseSqlServer(_databaseConnectionString).Options);

        public async ValueTask DisposeAsync()
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(_masterConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]";
            await command.ExecuteNonQueryAsync();
        }
    }
}