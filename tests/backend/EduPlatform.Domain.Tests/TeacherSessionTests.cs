using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class TeacherSessionTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
    private const string InitialHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string RotatedHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public void CreateStoresOnlyHashAndStartsUsable()
    {
        var accountId = Guid.NewGuid();
        var session = TeacherSession.Create(accountId, InitialHash, CreatedAt, CreatedAt.AddDays(30), "Windows");

        Assert.Equal(accountId, session.TeacherAccountId);
        Assert.Equal(InitialHash, session.RefreshTokenHash);
        Assert.NotEqual(Guid.Empty, session.TokenFamilyId);
        Assert.True(session.IsUsable(CreatedAt.AddMinutes(1), TimeSpan.FromDays(7)));
    }

    [Fact]
    public void RotateRefreshTokenReplacesHashAndUpdatesActivity()
    {
        var session = TeacherSession.Create(Guid.NewGuid(), InitialHash, CreatedAt, CreatedAt.AddDays(30));
        var rotatedAt = CreatedAt.AddHours(1);

        session.RotateRefreshToken(InitialHash, RotatedHash, rotatedAt, TimeSpan.FromDays(7));

        Assert.Equal(RotatedHash, session.RefreshTokenHash);
        Assert.Equal(rotatedAt, session.LastActivityAt);
    }

    [Fact]
    public void RevokeMakesSessionUnusableAndIsIdempotent()
    {
        var session = TeacherSession.Create(Guid.NewGuid(), InitialHash, CreatedAt, CreatedAt.AddDays(30));
        var revokedAt = CreatedAt.AddHours(1);

        session.Revoke(revokedAt);
        session.Revoke(revokedAt.AddHours(1));

        Assert.Equal(revokedAt, session.RevokedAt);
        Assert.False(session.IsUsable(revokedAt.AddMinutes(1), TimeSpan.FromDays(7)));
    }

    [Fact]
    public void CreateRejectsInvalidSessionData()
    {
        Assert.Throws<ArgumentException>(() =>
            TeacherSession.Create(Guid.Empty, InitialHash, CreatedAt, CreatedAt.AddDays(1)));
        Assert.Throws<ArgumentException>(() =>
            TeacherSession.Create(Guid.NewGuid(), "not-a-hash", CreatedAt, CreatedAt.AddDays(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TeacherSession.Create(Guid.NewGuid(), InitialHash, CreatedAt, CreatedAt));
    }
}
