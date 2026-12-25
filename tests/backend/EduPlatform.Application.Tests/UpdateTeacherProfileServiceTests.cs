using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class UpdateTeacherProfileServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UpdateChangesOnlyProfileOwnedByAuthenticatedActiveTeacher()
    {
        var id = Guid.NewGuid();
        var account = TeacherAccount.Create(id, "+989123456789", Now);
        account.VerifyPhone();
        var profile = TeacherProfile.Create(id, "Initial Name", Now);
        var profiles = new FakeProfiles(profile);
        var service = new UpdateTeacherProfileService(new FakeAccounts(account), profiles, new FixedTimeProvider(Now.AddMinutes(1)));

        var result = await service.UpdateAsync(id, "Updated Name", "Teacher bio", null, true, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Updated Name", result.DisplayName);
        Assert.True(profile.IsPubliclyVisible);
        Assert.Equal(1, profiles.SaveCount);
    }

    [Fact]
    public async Task UpdateRejectsUnknownOrInactiveTeacherWithoutChangingProfile()
    {
        var id = Guid.NewGuid();
        var account = TeacherAccount.Create(id, "+989123456789", Now);
        var profile = TeacherProfile.Create(id, "Initial Name", Now);
        var profiles = new FakeProfiles(profile);
        var service = new UpdateTeacherProfileService(new FakeAccounts(account), profiles, new FixedTimeProvider(Now.AddMinutes(1)));

        var result = await service.UpdateAsync(id, "Attempted Name", null, null, true, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal("Initial Name", profile.DisplayName);
        Assert.Equal(0, profiles.SaveCount);
    }

    private sealed class FakeAccounts(TeacherAccount account) : ITeacherAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(TeacherAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken) => Task.FromResult<TeacherAccount?>(account.Id == teacherProfileId ? account : null);
        public Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult<TeacherAccount?>(null);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeProfiles(TeacherProfile profile) : ITeacherProfileManagementRepository
    {
        public int SaveCount { get; private set; }
        public Task<TeacherProfile?> GetByIdAsync(Guid teacherId, CancellationToken cancellationToken) => Task.FromResult<TeacherProfile?>(profile.Id == teacherId ? profile : null);
        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
