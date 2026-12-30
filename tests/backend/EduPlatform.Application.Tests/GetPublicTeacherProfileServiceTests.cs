using EduPlatform.Application.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class GetPublicTeacherProfileServiceTests
{
    [Fact]
    public async Task ReturnsPublicProfileFromRepository()
    {
        var expected = new TeacherPublicProfile(Guid.NewGuid(), "مدرس نمونه", "معرفی", "avatar/ref");
        var repository = new FakeTeacherProfileRepository(expected);
        var service = new GetPublicTeacherProfileService(repository);

        var result = await service.GetAsync(expected.TeacherId, CancellationToken.None);

        Assert.Equal(expected, result);
        Assert.Equal(expected.TeacherId, repository.RequestedTeacherId);
    }

    [Fact]
    public async Task ReturnsNullWhenProfileIsNotPublicOrDoesNotExist()
    {
        var repository = new FakeTeacherProfileRepository(null);
        var service = new GetPublicTeacherProfileService(repository);

        var result = await service.GetAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task RejectsEmptyTeacherId()
    {
        var service = new GetPublicTeacherProfileService(new FakeTeacherProfileRepository(null));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetAsync(Guid.Empty, CancellationToken.None));
    }

    private sealed class FakeTeacherProfileRepository(TeacherPublicProfile? profile) : ITeacherProfileRepository
    {
        public Guid? RequestedTeacherId { get; private set; }

        public Task<TeacherPublicProfile?> GetPublicProfileAsync(Guid teacherId, CancellationToken cancellationToken)
        {
            RequestedTeacherId = teacherId;
            return Task.FromResult(profile);
        }
    }
}
