using EduPlatform.Domain.Content;

namespace EduPlatform.Application.Content;

/// <summary>
/// Coordinates teacher-owned course authoring and reviewer decisions.
/// API authorization remains a separate boundary and must supply authenticated actor IDs.
/// </summary>
public sealed class CourseManagementService(ICourseRepository courses, TimeProvider timeProvider)
{
    public async Task<Guid> CreateCourseAsync(
        Guid teacherId,
        string subjectCode,
        int gradeLevel,
        string title,
        string description,
        CancellationToken cancellationToken)
    {
        var course = Course.Create(
            teacherId, subjectCode, gradeLevel, title, description, timeProvider.GetUtcNow());
        await courses.AddAsync(course, cancellationToken);
        return course.Id;
    }

    public async Task<Guid> AddSectionAsync(
        Guid courseId,
        Guid teacherId,
        Guid versionId,
        string title,
        int sortOrder,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        var sectionId = course.GetVersion(versionId).AddSection(title, sortOrder, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
        return sectionId;
    }

    public async Task<Guid> AddLessonAsync(
        Guid courseId,
        Guid teacherId,
        Guid versionId,
        Guid sectionId,
        string title,
        LessonContentKind contentKind,
        string? textContent,
        string? assetReference,
        int sortOrder,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        var lessonId = course.GetVersion(versionId).AddLesson(
            sectionId, title, contentKind, textContent, assetReference, sortOrder, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
        return lessonId;
    }

    public async Task UpdateDraftMetadataAsync(
        Guid courseId,
        Guid teacherId,
        Guid versionId,
        string title,
        string description,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        course.GetVersion(versionId).UpdateMetadata(title, description, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateDraftClassificationAsync(
        Guid courseId,
        Guid teacherId,
        Guid versionId,
        string subjectCode,
        int gradeLevel,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        course.UpdateDraftClassification(versionId, subjectCode, gradeLevel, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task SubmitVersionAsync(
        Guid courseId,
        Guid teacherId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        course.SubmitVersion(versionId, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task ApproveVersionAsync(
        Guid courseId,
        Guid reviewerId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var course = await GetCourseAsync(courseId, cancellationToken);
        course.ApproveVersion(versionId, reviewerId, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task RejectVersionAsync(
        Guid courseId,
        Guid reviewerId,
        Guid versionId,
        string reason,
        CancellationToken cancellationToken)
    {
        var course = await GetCourseAsync(courseId, cancellationToken);
        course.RejectVersion(versionId, reviewerId, reason, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task RequestChangesAsync(
        Guid courseId,
        Guid reviewerId,
        Guid versionId,
        string feedback,
        CancellationToken cancellationToken)
    {
        var course = await GetCourseAsync(courseId, cancellationToken);
        course.RequestChanges(versionId, reviewerId, feedback, timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    public async Task ArchiveCourseAsync(
        Guid courseId,
        Guid teacherId,
        CancellationToken cancellationToken)
    {
        var course = await GetOwnedCourseAsync(courseId, teacherId, cancellationToken);
        course.Archive(timeProvider.GetUtcNow());
        await courses.SaveChangesAsync(cancellationToken);
    }

    private async Task<Course> GetOwnedCourseAsync(
        Guid courseId,
        Guid teacherId,
        CancellationToken cancellationToken)
    {
        var course = await GetCourseAsync(courseId, cancellationToken);
        if (course.OwnerTeacherId != teacherId)
            throw new UnauthorizedAccessException("The teacher does not own this course.");
        return course;
    }

    private async Task<Course> GetCourseAsync(Guid courseId, CancellationToken cancellationToken) =>
        await courses.GetByIdAsync(courseId, cancellationToken)
        ?? throw new KeyNotFoundException("Course was not found.");
}
