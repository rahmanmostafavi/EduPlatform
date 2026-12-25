using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class TeacherProfileTests
{
    [Fact]
    public void NewProfileIsPrivateUntilExplicitlyPublished()
    {
        var teacherId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var profile = TeacherProfile.Create(teacherId, "  مدرس نمونه  ", now);

        Assert.Equal(teacherId, profile.Id);
        Assert.Equal("مدرس نمونه", profile.DisplayName);
        Assert.False(profile.IsPubliclyVisible);
    }

    [Fact]
    public void PublicProfileRequiresDisplayNameAndStoresNormalizedOptionalDetails()
    {
        var profile = TeacherProfile.Create(Guid.NewGuid(), "مدرس نمونه", DateTimeOffset.UtcNow);
        profile.UpdatePublicDetails(" مدرس نمونه ", "  معرفی مدرس  ", " media/teachers/avatar.webp ", DateTimeOffset.UtcNow);
        profile.SetPublicVisibility(true, DateTimeOffset.UtcNow);

        Assert.True(profile.IsPubliclyVisible);
        Assert.Equal("مدرس نمونه", profile.DisplayName);
        Assert.Equal("معرفی مدرس", profile.Bio);
        Assert.Equal("media/teachers/avatar.webp", profile.AvatarReference);
    }

    [Fact]
    public void ProfileRejectsInvalidIdentityAndOversizedDisplayName()
    {
        Assert.Throws<ArgumentException>(() =>
            TeacherProfile.Create(Guid.Empty, "مدرس نمونه", DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            TeacherProfile.Create(Guid.NewGuid(), new string('م', 121), DateTimeOffset.UtcNow));
    }
    [Fact]
    public void UpdatingProfilePreservesVisibilityAndUpdatesTimestamp()
    {
        var createdAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var updatedAt = createdAt.AddDays(1);
        var profile = TeacherProfile.Create(Guid.NewGuid(), "مدرس", createdAt);
        profile.SetPublicVisibility(true, createdAt);

        profile.UpdatePublicDetails("مدرس جدید", "توضیحات", null, updatedAt);

        Assert.True(profile.IsPubliclyVisible);
        Assert.Equal("مدرس جدید", profile.DisplayName);
        Assert.Equal(updatedAt, profile.UpdatedAt);
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void DisplayNameLengthIsBounded(int length, bool valid)
    {
        var profile = TeacherProfile.Create(Guid.NewGuid(), "مدرس", DateTimeOffset.UtcNow);

        if (valid)
            profile.UpdatePublicDetails(new string('م', length), null, null, DateTimeOffset.UtcNow);
        else
            Assert.Throws<ArgumentException>(() =>
                profile.UpdatePublicDetails(new string('م', length), null, null, DateTimeOffset.UtcNow));
    }
}
