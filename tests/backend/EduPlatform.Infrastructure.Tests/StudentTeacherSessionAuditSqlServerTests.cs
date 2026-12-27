using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentTeacherSessionAuditSqlServerTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task AuditFailureRollsBackStudentAndTeacherSessionCreation()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformSessionAudit_{Guid.NewGuid():N}";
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
            await using (var migrate = new EduPlatformDbContext(options))
                await migrate.Database.MigrateAsync();

            var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            var student = StudentAccount.Create($"+989{Random.Shared.Next(100000000, 999999999)}", now);
            student.VerifyPhone();
            var teacherProfile = TeacherProfile.Create(Guid.NewGuid(), "SQL integration teacher", now);
            var teacher = TeacherAccount.Create(teacherProfile.Id, $"+989{Random.Shared.Next(100000000, 999999999)}", now);
            teacher.VerifyPhone();

            await using (var seed = new EduPlatformDbContext(options))
            {
                seed.StudentAccounts.Add(student);
                seed.TeacherProfiles.Add(teacherProfile);
                seed.TeacherAccounts.Add(teacher);
                await seed.SaveChangesAsync();
                await seed.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectStudentTeacherSessionAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] IN ('session.created', 'teacher.session.created'))
                        BEGIN
                            THROW 51003, 'Injected student/teacher session audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var context = new EduPlatformDbContext(options))
            {
                var transaction = new AdminIdentityTransaction(context);
                var studentService = new StudentSessionService(
                    new StudentAccountRepository(context), new StudentSessionRepository(context),
                    new SecurityAuditRepository(context), new FixedTimeProvider(now), transaction);
                var teacherService = new TeacherSessionService(
                    new TeacherAccountRepository(context), new TeacherSessionRepository(context),
                    new SecurityAuditRepository(context), new FixedTimeProvider(now), transaction);

                var studentFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    studentService.CreateAsync(student.Id, "student-audit-failure", CancellationToken.None));
                Assert.Equal(51003, Assert.IsType<SqlException>(studentFailure.InnerException).Number);

                var teacherFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    teacherService.CreateAsync(teacher.Id, "teacher-audit-failure", CancellationToken.None));
                Assert.Equal(51003, Assert.IsType<SqlException>(teacherFailure.InnerException).Number);
            }

            await using (var verifyRollback = new EduPlatformDbContext(options))
            {
                Assert.False(await verifyRollback.StudentSessions.AnyAsync(x => x.StudentAccountId == student.Id));
                Assert.False(await verifyRollback.TeacherSessions.AnyAsync(x => x.TeacherAccountId == teacher.Id));
                Assert.False(await verifyRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == student.Id || x.AccountId == teacher.Id));
                await verifyRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectStudentTeacherSessionAudit]");
            }

            CreatedStudentSession? createdStudentSession;
            CreatedTeacherSession? createdTeacherSession;
            await using (var successful = new EduPlatformDbContext(options))
            {
                var transaction = new AdminIdentityTransaction(successful);
                var studentService = new StudentSessionService(
                    new StudentAccountRepository(successful), new StudentSessionRepository(successful),
                    new SecurityAuditRepository(successful), new FixedTimeProvider(now), transaction);
                var teacherService = new TeacherSessionService(
                    new TeacherAccountRepository(successful), new TeacherSessionRepository(successful),
                    new SecurityAuditRepository(successful), new FixedTimeProvider(now), transaction);

                createdStudentSession = await studentService.CreateAsync(student.Id, "student-success", CancellationToken.None);
                createdTeacherSession = await teacherService.CreateAsync(teacher.Id, "teacher-success", CancellationToken.None);
                Assert.NotNull(createdStudentSession);
                Assert.NotNull(createdTeacherSession);
            }

            await using (var verifySuccess = new EduPlatformDbContext(options))
            {
                Assert.Single(await verifySuccess.StudentSessions.Where(x => x.StudentAccountId == student.Id).ToListAsync());
                Assert.Single(await verifySuccess.TeacherSessions.Where(x => x.TeacherAccountId == teacher.Id).ToListAsync());
                Assert.Single(await verifySuccess.SecurityAuditEvents.Where(x =>
                    x.AccountId == student.Id && x.EventType == "session.created").ToListAsync());
                Assert.Single(await verifySuccess.SecurityAuditEvents.Where(x =>
                    x.AccountId == teacher.Id && x.EventType == "teacher.session.created").ToListAsync());

                await verifySuccess.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectStudentTeacherRefreshAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] IN ('session.refresh', 'teacher.session.refresh'))
                        BEGIN
                            THROW 51005, 'Injected student/teacher refresh audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var refreshFailure = new EduPlatformDbContext(options))
            {
                var transaction = new AdminIdentityTransaction(refreshFailure);
                var studentService = new StudentSessionService(
                    new StudentAccountRepository(refreshFailure), new StudentSessionRepository(refreshFailure),
                    new SecurityAuditRepository(refreshFailure), new FixedTimeProvider(now), transaction);
                var teacherService = new TeacherSessionService(
                    new TeacherAccountRepository(refreshFailure), new TeacherSessionRepository(refreshFailure),
                    new SecurityAuditRepository(refreshFailure), new FixedTimeProvider(now), transaction);

                var studentFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    studentService.RotateAsync(createdStudentSession!.RefreshToken, CancellationToken.None));
                Assert.Equal(51005, Assert.IsType<SqlException>(studentFailure.InnerException).Number);

                var teacherFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    teacherService.RotateAsync(createdTeacherSession!.RefreshToken, CancellationToken.None));
                Assert.Equal(51005, Assert.IsType<SqlException>(teacherFailure.InnerException).Number);
            }

            await using (var verifyRefreshRollback = new EduPlatformDbContext(options))
            {
                var studentHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(createdStudentSession!.RefreshToken)));
                var teacherHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(createdTeacherSession!.RefreshToken)));
                Assert.Equal(studentHash, await verifyRefreshRollback.StudentSessions
                    .Where(x => x.StudentAccountId == student.Id).Select(x => x.RefreshTokenHash).SingleAsync());
                Assert.Equal(teacherHash, await verifyRefreshRollback.TeacherSessions
                    .Where(x => x.TeacherAccountId == teacher.Id).Select(x => x.RefreshTokenHash).SingleAsync());
                Assert.False(await verifyRefreshRollback.ConsumedStudentRefreshTokens.AnyAsync(x => x.StudentAccountId == student.Id));
                Assert.False(await verifyRefreshRollback.ConsumedTeacherRefreshTokens.AnyAsync(x => x.TeacherAccountId == teacher.Id));
                Assert.False(await verifyRefreshRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == student.Id && x.EventType == "session.refresh"));
                Assert.False(await verifyRefreshRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == teacher.Id && x.EventType == "teacher.session.refresh"));
                await verifyRefreshRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectStudentTeacherRefreshAudit]");
            }

            await using (var verifySuccess = new EduPlatformDbContext(options))
            {
                await verifySuccess.Database.ExecuteSqlRawAsync("""
                    CREATE OR ALTER TRIGGER [identity].[TR_TestRejectStudentTeacherLogoutAudit]
                    ON [identity].[SecurityAuditEvents]
                    AFTER INSERT
                    AS
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM inserted
                            WHERE [EventType] IN ('session.logout', 'teacher.session.logout'))
                        BEGIN
                            THROW 51004, 'Injected student/teacher logout audit failure.', 1;
                        END
                    END
                    """);
            }

            await using (var logoutFailure = new EduPlatformDbContext(options))
            {
                var transaction = new AdminIdentityTransaction(logoutFailure);
                var studentService = new StudentSessionService(
                    new StudentAccountRepository(logoutFailure), new StudentSessionRepository(logoutFailure),
                    new SecurityAuditRepository(logoutFailure), new FixedTimeProvider(now), transaction);
                var teacherService = new TeacherSessionService(
                    new TeacherAccountRepository(logoutFailure), new TeacherSessionRepository(logoutFailure),
                    new SecurityAuditRepository(logoutFailure), new FixedTimeProvider(now), transaction);

                var studentFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    studentService.RevokeByRefreshTokenAsync(createdStudentSession!.RefreshToken, CancellationToken.None));
                Assert.Equal(51004, Assert.IsType<SqlException>(studentFailure.InnerException).Number);

                var teacherFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    teacherService.RevokeByRefreshTokenAsync(createdTeacherSession!.RefreshToken, CancellationToken.None));
                Assert.Equal(51004, Assert.IsType<SqlException>(teacherFailure.InnerException).Number);
            }

            await using (var verifyLogoutRollback = new EduPlatformDbContext(options))
            {
                Assert.Null(await verifyLogoutRollback.StudentSessions
                    .Where(x => x.StudentAccountId == student.Id).Select(x => x.RevokedAt).SingleAsync());
                Assert.Null(await verifyLogoutRollback.TeacherSessions
                    .Where(x => x.TeacherAccountId == teacher.Id).Select(x => x.RevokedAt).SingleAsync());
                Assert.False(await verifyLogoutRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == student.Id && x.EventType == "session.logout"));
                Assert.False(await verifyLogoutRollback.SecurityAuditEvents.AnyAsync(x =>
                    x.AccountId == teacher.Id && x.EventType == "teacher.session.logout"));
                await verifyLogoutRollback.Database.ExecuteSqlRawAsync(
                    "DROP TRIGGER [identity].[TR_TestRejectStudentTeacherLogoutAudit]");
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
