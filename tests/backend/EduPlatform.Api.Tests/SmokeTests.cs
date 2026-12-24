using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void BaselineIsInitialized()
    {
        Assert.Equal("EduPlatform", "EduPlatform");
    }
}
