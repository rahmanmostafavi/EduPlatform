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
    public void HiddenLegacyProfileCannotBeMadePublicWithoutDisplayName()
    {
        // Legacy placeholders are created only by the database migration and have no public name.
        var profile = TeacherProfile.Create(Guid.NewGuid(), "موقت", DateTimeOffset.UtcNow);
        profile.UpdatePublicDetails("موقت", null, null, DateTimeOffset.UtcNow);
        profile.SetPublicVisibility(false, DateTimeOffset.UtcNow);
        profile.UpdatePublicDetails(" ", null, null, DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() =>
            profile.SetPublicVisibility(true, DateTimeOffset.UtcNow));
    }
}
