using System.Text;
using EduPlatform.Api.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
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
    public void OnlySqlServerDeadlockVictimErrorIsClassifiedAsDeadlock(int errorNumber, bool expected)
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
        Assert.False(SqlServerDeadlockDetector.IsDeadlock(new InvalidOperationException("database unavailable")));
    }

    [Theory]
    [MemberData(nameof(RefreshConflictResults))]
    public async Task DeadlockConflictResponsesAreHttp409AndDoNotExposeSqlDetails(Func<IResult> createResult)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .Configure<JsonOptions>(_ => { })
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        await using var body = new MemoryStream();
        context.Response.Body = body;

        await createResult().ExecuteAsync(context);

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        body.Position = 0;
        var payload = await new StreamReader(body, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("sign in again", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1205", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("SqlException", payload, StringComparison.Ordinal);
        services.Dispose();
    }

    public static IEnumerable<object[]> RefreshConflictResults =>
    [
        [new Func<IResult>(SqlServerDeadlockResponse.ForStudent)],
        [new Func<IResult>(SqlServerDeadlockResponse.ForTeacher)]
    ];
}
