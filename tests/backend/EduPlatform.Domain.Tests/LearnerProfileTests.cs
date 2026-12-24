using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class LearnerProfileTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateBuildsProfileOwnedByAccount()
    {
        var accountId = Guid.NewGuid();

        var profile = LearnerProfile.Create(accountId, "  علی  ", 7, Now);

        Assert.NotEqual(Guid.Empty, profile.Id);
        Assert.Equal(accountId, profile.OwnerAccountId);
        Assert.Equal("علی", profile.DisplayName);
        Assert.Equal(7, profile.GradeLevel);
        Assert.Equal(Now, profile.CreatedAt);
        Assert.Equal(Now, profile.UpdatedAt);
    }

    [Fact]
    public void GradeProgressionPreservesProfileIdentityAndOwnership()
    {
        var accountId = Guid.NewGuid();
        var profile = LearnerProfile.Create(accountId, "علی", 7, Now);
        var profileId = profile.Id;

        profile.UpdateGradeLevel(8, Now.AddYears(1));

        Assert.Equal(profileId, profile.Id);
        Assert.Equal(accountId, profile.OwnerAccountId);
        Assert.Equal(8, profile.GradeLevel);
        Assert.Equal(Now, profile.CreatedAt);
        Assert.Equal(Now.AddYears(1), profile.UpdatedAt);
    }

    [Fact]
    public void DisplayNameCanBeUpdatedWithoutReplacingProfile()
    {
        var profile = LearnerProfile.Create(Guid.NewGuid(), "علی", 7, Now);
        var profileId = profile.Id;

        profile.UpdateDisplayName("محمد", Now.AddMinutes(1));

        Assert.Equal(profileId, profile.Id);
        Assert.Equal("محمد", profile.DisplayName);
    }

    [Fact]
    public void CreateRejectsMissingOwnerAndInvalidGradeOrName()
    {
        Assert.Throws<ArgumentException>(() =>
            LearnerProfile.Create(Guid.Empty, "علی", 7, Now));
        Assert.Throws<ArgumentException>(() =>
            LearnerProfile.Create(Guid.NewGuid(), " ", 7, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LearnerProfile.Create(Guid.NewGuid(), "علی", 13, Now));
    }

    [Fact]
    public void GradeUpdateRejectsValuesOutsideSchoolRange()
    {
        var profile = LearnerProfile.Create(Guid.NewGuid(), "علی", 7, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            profile.UpdateGradeLevel(0, Now.AddDays(1)));
        Assert.Equal(7, profile.GradeLevel);
    }
}
