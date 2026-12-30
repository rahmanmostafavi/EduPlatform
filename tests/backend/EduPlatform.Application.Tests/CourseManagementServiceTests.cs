using EduPlatform.Application.Content;
using EduPlatform.Domain.Content;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class CourseManagementServiceTests
{
    [Fact]
    public async Task TeacherCanAuthorAndSubmitCourseAndReviewerCanPublishIt()
    {
        var repository = new FakeCourseRepository();
        var service = new CourseManagementService(repository, TimeProvider.System);
        var teacherId = Guid.NewGuid();
        var reviewerId = Guid.NewGuid();

        var courseId = await service.CreateCourseAsync(
            teacherId, "MATHEMATICS", 7, "ریاضی هفتم", "دوره آزمایشی", CancellationToken.None);
        var course = Assert.IsType<Course>(repository.Courses[courseId]);
        var versionId = Assert.Single(course.Versions).Id;

        var sectionId = await service.AddSectionAsync(
            courseId, teacherId, versionId, "فصل اول", 0, CancellationToken.None);
        await service.AddLessonAsync(
            courseId, teacherId, versionId, sectionId, "درس اول",
            LessonContentKind.Text, "متن آموزشی", null, 0, CancellationToken.None);
        await service.SubmitVersionAsync(courseId, teacherId, versionId, CancellationToken.None);
        await service.ApproveVersionAsync(courseId, reviewerId, versionId, CancellationToken.None);

        Assert.Equal(CourseVersionStatus.Published, course.GetVersion(versionId).Status);
        Assert.Equal(versionId, course.CurrentPublishedVersionId);
        Assert.Equal(5, repository.SaveCount);
    }

    [Fact]
    public async Task TeacherCannotModifyAnotherTeachersCourse()
    {
        var repository = new FakeCourseRepository();
        var service = new CourseManagementService(repository, TimeProvider.System);
        var ownerId = Guid.NewGuid();
        var courseId = await service.CreateCourseAsync(
            ownerId, "MATHEMATICS", 7, "ریاضی هفتم", "دوره آزمایشی", CancellationToken.None);
        var versionId = Assert.Single(repository.Courses[courseId].Versions).Id;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.AddSectionAsync(
                courseId, Guid.NewGuid(), versionId, "فصل غیرمجاز", 0, CancellationToken.None));
        Assert.Equal(1, repository.SaveCount);
    }

    private sealed class FakeCourseRepository : ICourseRepository
    {
        public Dictionary<Guid, Course> Courses { get; } = [];
        public int SaveCount { get; private set; }

        public Task AddAsync(Course course, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Courses.Add(course.Id, course);
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task<Course?> GetByIdAsync(Guid courseId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Courses.TryGetValue(courseId, out var course);
            return Task.FromResult(course);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
