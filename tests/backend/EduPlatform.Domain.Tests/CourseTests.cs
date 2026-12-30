using EduPlatform.Domain.Content;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class CourseTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly Guid ReviewerId = Guid.NewGuid();

    private static Course CreateCourse() =>
        Course.Create(TeacherId, "MATH", 7, "ریاضی هفتم", "دوره جامع ریاضی پایه هفتم", Now);

    private static Guid AddTextLesson(CourseVersion version)
    {
        var sectionId = version.AddSection("فصل اول", 0, Now);
        return version.AddLesson(
            sectionId, "اعداد صحیح", LessonContentKind.Text,
            "محتوای آموزشی", null, 0, Now);
    }

    [Fact]
    public void CreateBuildsFirstDraftVersion()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);

        Assert.Equal(1, version.VersionNumber);
        Assert.Equal(CourseVersionStatus.Draft, version.Status);
        Assert.Null(course.CurrentPublishedVersionId);
        Assert.Equal(7, course.GradeLevel);
    }

    [Fact]
    public void SubmitRequiresAtLeastOneLesson()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);

        Assert.Throws<InvalidOperationException>(() => course.SubmitVersion(version.Id, Now));
    }

    [Fact]
    public void PublishedCourseVersionCannotBeEdited()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        AddTextLesson(version);
        course.SubmitVersion(version.Id, Now);
        course.ApproveVersion(version.Id, ReviewerId, Now);

        Assert.Throws<InvalidOperationException>(() =>
            version.UpdateMetadata("تغییر غیرمجاز", "توضیحات", Now));
        Assert.Throws<InvalidOperationException>(() =>
            version.AddSection("فصل جدید", 1, Now));
    }

    [Fact]
    public void ApprovalPublishesOnlySubmittedVersion()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        AddTextLesson(version);

        Assert.Throws<InvalidOperationException>(() =>
            course.ApproveVersion(version.Id, ReviewerId, Now));

        course.SubmitVersion(version.Id, Now);
        course.ApproveVersion(version.Id, ReviewerId, Now);

        Assert.Equal(version.Id, course.CurrentPublishedVersionId);
        Assert.Equal(CourseVersionStatus.Published, version.Status);
        Assert.Equal(ReviewerId, version.ReviewerId);
    }

    [Fact]
    public void RevisionCopiesPublishedStructureWithoutMutatingPublishedVersion()
    {
        var course = CreateCourse();
        var published = Assert.Single(course.Versions);
        AddTextLesson(published);
        course.SubmitVersion(published.Id, Now);
        course.ApproveVersion(published.Id, ReviewerId, Now);

        var revision = course.CreateRevision(Now.AddDays(1));

        Assert.Equal(2, revision.VersionNumber);
        Assert.Equal(CourseVersionStatus.Draft, revision.Status);
        Assert.Equal(published.Title, revision.Title);
        Assert.Single(revision.Sections);
        Assert.Single(Assert.Single(revision.Sections).Lessons);
        Assert.Equal(published.Id, course.CurrentPublishedVersionId);

        revision.UpdateMetadata("ویرایش دوره", "نسخه جدید", Now.AddDays(1));
        revision.UpdateClassification("SCIENCE", 8, Now.AddDays(1));
        Assert.Equal("ریاضی هفتم", published.Title);
        Assert.Equal("MATH", course.SubjectCode);
        Assert.Equal(7, course.GradeLevel);
        course.SubmitVersion(revision.Id, Now.AddDays(2));
        course.ApproveVersion(revision.Id, ReviewerId, Now.AddDays(3));
        Assert.Equal("SCIENCE", course.SubjectCode);
        Assert.Equal(8, course.GradeLevel);
    }

    [Fact]
    public void RejectedSubmissionRequiresReasonAndCanBeRevised()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        AddTextLesson(version);
        course.SubmitVersion(version.Id, Now);

        Assert.Throws<ArgumentException>(() =>
            course.RejectVersion(version.Id, ReviewerId, " ", Now));

        course.RejectVersion(version.Id, ReviewerId, "نیازمند اصلاح محتوا", Now);

        Assert.Equal(CourseVersionStatus.Rejected, version.Status);
        Assert.Equal("نیازمند اصلاح محتوا", version.ReviewFeedback);
        Assert.Throws<InvalidOperationException>(() => course.SubmitVersion(version.Id, Now));
    }

    [Fact]
    public void RequestChangesReturnsSubmissionToEditableDraftWithFeedback()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        AddTextLesson(version);
        course.SubmitVersion(version.Id, Now);
        course.RequestChanges(version.Id, ReviewerId, "مثال بیشتری اضافه شود", Now);

        Assert.Equal(CourseVersionStatus.Draft, version.Status);
        Assert.Equal("مثال بیشتری اضافه شود", version.ReviewFeedback);
        version.UpdateMetadata("ریاضی هفتم - اصلاح‌شده", "توضیحات", Now.AddMinutes(1));
    }

    [Fact]
    public void DuplicateSectionAndLessonOrdersAreRejected()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        var sectionId = version.AddSection("فصل اول", 0, Now);
        Assert.Throws<InvalidOperationException>(() => version.AddSection("تکراری", 0, Now));
        version.AddLesson(sectionId, "درس اول", LessonContentKind.Text, "متن", null, 0, Now);
        Assert.Throws<InvalidOperationException>(() =>
            version.AddLesson(sectionId, "درس دوم", LessonContentKind.Text, "متن", null, 0, Now));
    }

    [Fact]
    public void VideoAndPdfLessonsRequireAssetReferences()
    {
        var course = CreateCourse();
        var version = Assert.Single(course.Versions);
        var sectionId = version.AddSection("فصل", 0, Now);

        Assert.Throws<ArgumentException>(() =>
            version.AddLesson(sectionId, "ویدئو", LessonContentKind.Video, null, null, 0, Now));
        Assert.Throws<ArgumentException>(() =>
            version.AddLesson(sectionId, "جزوه", LessonContentKind.Pdf, null, null, 0, Now));
    }

    [Fact]
    public void ArchivedCourseCannotBeChanged()
    {
        var course = CreateCourse();
        course.Archive(Now);

        Assert.Throws<InvalidOperationException>(() => course.CreateRevision(Now.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => course.CreateRevision(Now.AddDays(1)));
    }
}
