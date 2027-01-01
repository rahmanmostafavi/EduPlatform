using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Commerce;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class CourseOfferRepositorySqlServerTests
{
    [Fact]
    public async Task ResolvesOnlyTheOfferForTheCurrentPublishedVersionAndActiveCourse()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return;

        var databaseName = $"EduPlatformCourseOffer_{Guid.NewGuid():N}";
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
            var firstVersion = course.Versions.Single();
            var sectionId = firstVersion.AddSection("فصل اول", 0, now);
            firstVersion.AddLesson(sectionId, "درس اول", LessonContentKind.Text,
                "محتوای نمونه", null, 0, now);
            course.SubmitVersion(firstVersion.Id, now);
            course.ApproveVersion(firstVersion.Id, Guid.NewGuid(), now);

            var offer = CourseOffer.Create(course.Id, firstVersion.Id, 100_000, 10_000, 8_000, now);
            context.TeacherProfiles.Add(teacher);
            context.Courses.Add(course);
            context.CourseOffers.Add(offer);
            await context.SaveChangesAsync();

            var repository = new CourseOfferRepository(context);
            var initial = await repository.GetCurrentOfferAsync(course.Id, CancellationToken.None);
            Assert.NotNull(initial);
            Assert.Equal(firstVersion.Id, initial!.CourseVersionId);
            Assert.Equal(100_000, initial.ListPriceAmount);
            Assert.Equal(10_000, initial.DiscountAmount);
            Assert.Equal(8_000, initial.TeacherRevenueShareBasisPoints);
            Assert.Equal("IRR", initial.CurrencyCode);

            // Publishing a new immutable version must not silently reuse the previous
            // version's offer. The administrator must explicitly bind approved terms.
            var secondVersion = course.CreateRevision(now.AddHours(1));
            course.SubmitVersion(secondVersion.Id, now.AddHours(1));
            course.ApproveVersion(secondVersion.Id, Guid.NewGuid(), now.AddHours(2));
            await context.SaveChangesAsync();

            Assert.Null(await repository.GetCurrentOfferAsync(course.Id, CancellationToken.None));

            offer.UpdateTerms(secondVersion.Id, 120_000, 20_000, 7_500, true, now.AddHours(2));
            await context.SaveChangesAsync();

            var revised = await repository.GetCurrentOfferAsync(course.Id, CancellationToken.None);
            Assert.NotNull(revised);
            Assert.Equal(secondVersion.Id, revised!.CourseVersionId);
            Assert.Equal(120_000, revised.ListPriceAmount);
            Assert.Equal(20_000, revised.DiscountAmount);
            Assert.Equal(7_500, revised.TeacherRevenueShareBasisPoints);

            offer.UpdateTerms(secondVersion.Id, 120_000, 20_000, 7_500, false, now.AddHours(3));
            await context.SaveChangesAsync();
            Assert.Null(await repository.GetCurrentOfferAsync(course.Id, CancellationToken.None));

            offer.UpdateTerms(secondVersion.Id, 120_000, 20_000, 7_500, true, now.AddHours(4));
            course.Archive(now.AddHours(4));
            await context.SaveChangesAsync();
            Assert.Null(await repository.GetCurrentOfferAsync(course.Id, CancellationToken.None));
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
