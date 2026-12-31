using EduPlatform.Api.Identity;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class SqlServerDeadlockDetectorTests
{
    [Theory]
    [InlineData(1205, true)]
    [InlineData(2601, false)]
    [InlineData(2627, false)]
    [InlineData(1222, false)]
    [InlineData(0, false)]
    public void OnlySqlServerDeadlockVictimNumberIsClassifiedAsDeadlock(int errorNumber, bool expected)
    {
        Assert.Equal(expected, SqlServerDeadlockDetector.IsDeadlockNumber(errorNumber));
    }

    [Fact]
    public void NullExceptionIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => SqlServerDeadlockDetector.IsDeadlock(null!));
    }

    [Fact]
    public void NonSqlExceptionIsNotClassifiedAsDeadlock()
    {
        Assert.False(SqlServerDeadlockDetector.IsDeadlock(
            new InvalidOperationException("database unavailable")));
    }
}
