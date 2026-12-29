using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentSessionAuthorizationSqlServerTests
{
    [Fact]
    public async Task SqlRepositoryAuthorizesOnlyActiveSessionBoundToAccountWithinExpiryWindows()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return;

        var databaseName = $"EduPlatformStudentAuth_{Guid.NewGuid():N}";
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
            await using var context = new EduPlatformDbContext(options);
            await context.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            var account = StudentAccount.Create("+989123456789", now.AddDays(-40));
            account.VerifyPhone();
            var otherAccount = StudentAccount.Create("+989123456780", now.AddDays(-40));
            otherAccount.VerifyPhone();

            var active = StudentSession.Create(account.Id, Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, 'A')[..64],
                now.AddHours(-1), now.AddDays(30), "active-device");
            var revoked = StudentSession.Create(account.Id, Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, 'B')[..64],
                now.AddHours(-1), now.AddDays(30), "revoked-device");
            revoked.Revoke(now.AddMinutes(-1));
            var expired = StudentSession.Create(account.Id, Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, 'C')[..64],
                now.AddDays(-2), now.AddDays(-1), "expired-device");
            var inactive = StudentSession.Create(account.Id, Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, 'D')[..64],
                now.AddDays(-31), now.AddDays(5), "inactive-device");
            var otherAccountSession = StudentSession.Create(otherAccount.Id,
                Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, 'E')[..64],
                now.AddHours(-1), now.AddDays(30), "other-account-device");

            context.StudentAccounts.AddRange(account, otherAccount);
            context.StudentSessions.AddRange(active, revoked, expired, inactive, otherAccountSession);
            await context.SaveChangesAsync();

            var repository = new StudentSessionRepository(context);
            var inactivityLimit = TimeSpan.FromDays(30);
            Assert.True(await repository.IsActiveAsync(account.Id, active.Id, now, inactivityLimit, CancellationToken.None));
            Assert.False(await repository.IsActiveAsync(account.Id, revoked.Id, now, inactivityLimit, CancellationToken.None));
            Assert.False(await repository.IsActiveAsync(account.Id, expired.Id, now, inactivityLimit, CancellationToken.None));
            Assert.False(await repository.IsActiveAsync(account.Id, inactive.Id, now, inactivityLimit, CancellationToken.None));
            Assert.False(await repository.IsActiveAsync(account.Id, otherAccountSession.Id, now, inactivityLimit, CancellationToken.None));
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
