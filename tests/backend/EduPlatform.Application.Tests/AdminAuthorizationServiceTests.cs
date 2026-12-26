using EduPlatform.Application.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class AdminAuthorizationServiceTests
{
    [Fact]
    public async Task WildcardPermissionGrantsAnyPermission()
    {
        var service = new AdminAuthorizationService(new FakeRepository(["*"]));
        Assert.True(await service.HasPermissionAsync(Guid.NewGuid(), "courses.publish", CancellationToken.None));
    }

    [Fact]
    public async Task ExplicitPermissionIsMatchedCaseInsensitively()
    {
        var service = new AdminAuthorizationService(new FakeRepository(["courses.publish"]));
        Assert.True(await service.HasPermissionAsync(Guid.NewGuid(), "Courses.Publish", CancellationToken.None));
        Assert.False(await service.HasPermissionAsync(Guid.NewGuid(), "courses.delete", CancellationToken.None));
    }

    [Fact]
    public async Task EmptyAccountOrPermissionIsDenied()
    {
        var service = new AdminAuthorizationService(new FakeRepository(["*"]));
        Assert.False(await service.HasPermissionAsync(Guid.Empty, "courses.publish", CancellationToken.None));
        Assert.False(await service.HasPermissionAsync(Guid.NewGuid(), " ", CancellationToken.None));
    }

    private sealed class FakeRepository(IReadOnlyList<string> permissions) : IAdminAuthorizationRepository
    {
        public Task<bool> AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken) =>
            Task.FromResult(true);
        public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult(permissions);
        public Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(adminAccountId != Guid.Empty && sessionId != Guid.Empty);
    }
}
