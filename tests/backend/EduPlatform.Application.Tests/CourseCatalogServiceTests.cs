using EduPlatform.Application.Content;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class CourseCatalogServiceTests
{
    [Fact]
    public async Task SearchIsTrimmedAndWhitespaceIsCollapsed()
    {
        var repository = new FakeCatalogRepository();
        var service = new CourseCatalogService(repository);

        var result = await service.GetPublishedCoursesAsync(
            new CourseCatalogQuery("  ریاضی   هفتم  ", " MATHEMATICS ", 7, 1, 20),
            CancellationToken.None);

        Assert.Equal("ریاضی هفتم", repository.Search);
        Assert.Equal("MATHEMATICS", repository.SubjectCode);
        Assert.Equal(7, repository.GradeLevel);
        Assert.Equal(0, repository.Skip);
        Assert.Equal(20, repository.Take);
        Assert.Equal(1, result.TotalPages);
    }


    [Theory]
    [InlineData("ي", "ی")]
    [InlineData("ى", "ی")]
    [InlineData("ك", "ک")]
    public async Task SearchNormalizesArabicAndPersianCharacterVariants(
        string inputCharacter,
        string expectedCharacter)
    {
        var repository = new FakeCatalogRepository();
        var service = new CourseCatalogService(repository);

        await service.GetPublishedCoursesAsync(
            new CourseCatalogQuery($"ریاض{inputCharacter}", null, null, 1, 20),
            CancellationToken.None);

        Assert.Equal($"ریاض{expectedCharacter}".ToUpperInvariant(), repository.Search);
    }


    [Fact]
    public async Task SubjectCodeFilterIsTrimmedAndCaseInsensitive()
    {
        var repository = new FakeCatalogRepository();
        var service = new CourseCatalogService(repository);

        await service.GetPublishedCoursesAsync(
            new CourseCatalogQuery(null, "  math  ", null, 1, 20),
            CancellationToken.None);

        Assert.Equal("MATH", repository.SubjectCode);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 51)]
    [InlineData(10001, 20)]
    public async Task InvalidPaginationIsRejected(int page, int pageSize)
    {
        var service = new CourseCatalogService(new FakeCatalogRepository());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetPublishedCoursesAsync(
                new CourseCatalogQuery(null, null, null, page, pageSize),
                CancellationToken.None));
    }

    [Fact]
    public async Task PublishedTeacherDisplayNameIsPreservedInCatalogResults()
    {
        var teacherName = "مدرس ریاضی";
        var repository = new FakeCatalogRepository(teacherDisplayName: teacherName);
        var service = new CourseCatalogService(repository);

        var result = await service.GetPublishedCoursesAsync(
            new CourseCatalogQuery(null, null, null, 1, 20),
            CancellationToken.None);

        Assert.Equal(teacherName, Assert.Single(result.Items).TeacherDisplayName);
    }
    [Fact]
    public async Task EmptyCatalogHasNoPages()
    {
        var service = new CourseCatalogService(new FakeCatalogRepository(totalItems: 0));

        var result = await service.GetPublishedCoursesAsync(
            new CourseCatalogQuery(null, null, null, 1, 20),
            CancellationToken.None);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalItems);
        Assert.Equal(0, result.TotalPages);
    }

    private sealed class FakeCatalogRepository(int totalItems = 1, string? teacherDisplayName = null) : ICourseCatalogRepository
    {
        public string? Search { get; private set; }
        public string? SubjectCode { get; private set; }
        public int? GradeLevel { get; private set; }
        public int Skip { get; private set; }
        public int Take { get; private set; }

        public Task<(IReadOnlyList<CourseCatalogItem> Items, int TotalItems)> GetPublishedPageAsync(
            string? search,
            string? subjectCode,
            int? gradeLevel,
            int skip,
            int take,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Search = search;
            SubjectCode = subjectCode;
            GradeLevel = gradeLevel;
            Skip = skip;
            Take = take;
            IReadOnlyList<CourseCatalogItem> items = totalItems == 0
                ? []
                : [new CourseCatalogItem(Guid.NewGuid(), Guid.NewGuid(), "ریاضی هفتم", "شرح", "MATHEMATICS", 7, DateTimeOffset.UtcNow, teacherDisplayName)];
            return Task.FromResult((items, totalItems));
        }
    }
}
