using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class StudentSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private const string FirstHash = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private const string SecondHash = "FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210";

    [Fact]
    public void CreateBuildsActiveSessionWithNewTokenFamily()
    {
        var session = StudentSession.Create(Guid.NewGuid(), FirstHash, Now, Now.AddDays(30), "Android");

        Assert.NotEqual(Guid.Empty, session.Id);
        Assert.NotEqual(Guid.Empty, session.TokenFamilyId);
        Assert.Equal(FirstHash, session.RefreshTokenHash);
        Assert.Equal(Now, session.LastActivityAt);
        Assert.Null(session.RevokedAt);
        Assert.True(session.IsUsable(Now.AddDays(1), TimeSpan.FromDays(30)));
    }

    [Fact]
    public void RotateRefreshTokenReplacesHashAndUpdatesActivity()
    {
        var session = StudentSession.Create(Guid.NewGuid(), FirstHash, Now, Now.AddDays(30));

        session.RotateRefreshToken(FirstHash, SecondHash, Now.AddDays(2), TimeSpan.FromDays(30), TimeSpan.FromDays(30));

        Assert.Equal(SecondHash, session.RefreshTokenHash);
        Assert.Equal(Now.AddDays(2), session.LastActivityAt);
        Assert.Equal(Now.AddDays(32), session.RefreshTokenExpiresAt);
    }

    [Fact]
    public void RotateRefreshTokenRejectsStaleToken()
    {
        var session = StudentSession.Create(Guid.NewGuid(), FirstHash, Now, Now.AddDays(30));

        Assert.Throws<InvalidOperationException>(() =>
            session.RotateRefreshToken(SecondHash, FirstHash, Now.AddDays(1), TimeSpan.FromDays(30), TimeSpan.FromDays(30)));
    }

    [Fact]
    public void RevokedSessionIsNoLongerUsable()
    {
        var session = StudentSession.Create(Guid.NewGuid(), FirstHash, Now, Now.AddDays(30));

        session.Revoke(Now.AddDays(1));

        Assert.Equal(Now.AddDays(1), session.RevokedAt);
        Assert.False(session.IsUsable(Now.AddDays(1), TimeSpan.FromDays(30)));
    }

    [Fact]
    public void InactivityLimitExpiresSession()
    {
        var session = StudentSession.Create(Guid.NewGuid(), FirstHash, Now, Now.AddDays(30));

        Assert.False(session.IsUsable(Now.AddDays(30), TimeSpan.FromDays(30)));
    }
}
