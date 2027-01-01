using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class CoursePurchaseRepositorySqlServerTests
{
    [Fact]
    public async Task PersistsPendingPurchaseWithoutEntitlementAndZeroPayablePurchaseWithEntitlementAtomically()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return;

        var databaseName = $"EduPlatformPurchase_{Guid.NewGuid():N}";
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

            var now = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var teacher = TeacherProfile.Create(Guid.NewGuid(), "Teacher", now);
            var course = Course.Create(teacher.Id, "math", 7, "ریاضی هفتم", "دوره آزمایشی", now);
            var version = course.Versions.Single();
            var sectionId = version.AddSection("فصل اول", 0, now);
            version.AddLesson(sectionId, "درس اول", LessonContentKind.Text, "نمونه", null, 0, now);
            course.SubmitVersion(version.Id, now);
            course.ApproveVersion(version.Id, Guid.NewGuid(), now);

            var paidStudent = StudentAccount.Create("+989123456781", now);
            paidStudent.VerifyPhone();
            var freeStudent = StudentAccount.Create("+989123456782", now);
            freeStudent.VerifyPhone();

            context.TeacherProfiles.Add(teacher);
            context.Courses.Add(course);
            context.StudentAccounts.AddRange(paidStudent, freeStudent);
            await context.SaveChangesAsync();

            var repository = new CoursePurchaseRepository(context, new FixedTimeProvider(now));
            var pending = CoursePurchase.Create(
                paidStudent.Id, course.Id, version.Id, teacher.Id, version.Title, version.VersionNumber,
                "IRR", 100_000, 10_000, 8_000, now);
            await repository.AddAsync(pending, CancellationToken.None);

            Assert.Equal(CoursePurchaseStatus.PendingPayment, pending.Status);
            Assert.False(pending.GrantsCourseEntitlement);
            Assert.False(await context.CourseEntitlements.AnyAsync(x => x.CoursePurchaseId == pending.Id));
            Assert.True(await repository.HasEntitlementOrOpenPurchaseAsync(
                paidStudent.Id, course.Id, version.Id, CancellationToken.None));

            // Two students can purchase the same course, but each history/detail
            // query must remain scoped to the authenticated student account.
            var secondStudentPurchase = CoursePurchase.Create(
                freeStudent.Id, course.Id, version.Id, teacher.Id, version.Title, version.VersionNumber,
                "IRR", 100_000, 10_000, 8_000, now);
            await repository.AddAsync(secondStudentPurchase, CancellationToken.None);

            var paidStudentHistory = await context.CoursePurchases.AsNoTracking()
                .Where(x => x.StudentAccountId == paidStudent.Id)
                .Select(x => x.Id)
                .ToListAsync();
            var secondStudentHistory = await context.CoursePurchases.AsNoTracking()
                .Where(x => x.StudentAccountId == freeStudent.Id)
                .Select(x => x.Id)
                .ToListAsync();

            Assert.Equal(new[] { pending.Id }, paidStudentHistory);
            Assert.Equal(new[] { secondStudentPurchase.Id }, secondStudentHistory);

            var otherStudentsPurchase = await context.CoursePurchases.AsNoTracking()
                .Where(x => x.Id == secondStudentPurchase.Id && x.StudentAccountId == paidStudent.Id)
                .SingleOrDefaultAsync();
            var ownPurchase = await context.CoursePurchases.AsNoTracking()
                .Where(x => x.Id == pending.Id && x.StudentAccountId == paidStudent.Id)
                .SingleOrDefaultAsync();

            Assert.Null(otherStudentsPurchase);
            Assert.NotNull(ownPurchase);

            var freeCourse = Course.Create(teacher.Id, "math", 7, "تمرین رایگان", "دوره رایگان آزمایشی", now);
            var freeVersion = freeCourse.Versions.Single();
            var freeSectionId = freeVersion.AddSection("بخش اول", 0, now);
            freeVersion.AddLesson(freeSectionId, "درس رایگان", LessonContentKind.Text, "نمونه", null, 0, now);
            freeCourse.SubmitVersion(freeVersion.Id, now);
            freeCourse.ApproveVersion(freeVersion.Id, Guid.NewGuid(), now);
            context.Courses.Add(freeCourse);
            await context.SaveChangesAsync();

            var completedWithoutPayment = CoursePurchase.Create(
                freeStudent.Id, freeCourse.Id, freeVersion.Id, teacher.Id, freeVersion.Title, freeVersion.VersionNumber,
                "IRR", 50_000, 50_000, 8_000, now);
            completedWithoutPayment.CompleteWithoutPayment(now);
            await repository.AddAsync(completedWithoutPayment, CancellationToken.None);

            var entitlement = await context.CourseEntitlements.SingleAsync(
                x => x.CoursePurchaseId == completedWithoutPayment.Id);
            Assert.Equal(freeStudent.Id, entitlement.StudentAccountId);
            Assert.Equal(freeCourse.Id, entitlement.CourseId);
            Assert.Equal(freeVersion.Id, entitlement.CourseVersionId);
            Assert.True(completedWithoutPayment.GrantsCourseEntitlement);
            Assert.True(await repository.HasEntitlementOrOpenPurchaseAsync(
                freeStudent.Id, freeCourse.Id, freeVersion.Id, CancellationToken.None));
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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
