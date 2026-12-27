using EduPlatform.Tools.AdminBootstrap;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class BootstrapPasswordInputTests
{
    [Theory]
    [InlineData(15)]
    [InlineData(257)]
    public void Validate_RejectsPasswordOutsideAllowedLength(int length)
    {
        var password = new string('x', length);

        Assert.Throws<ArgumentException>(() => BootstrapPasswordInput.Validate(password));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(256)]
    public void Validate_AcceptsBoundaryLengths(int length)
    {
        BootstrapPasswordInput.Validate(new string('x', length));
    }

    [Fact]
    public void ReadHidden_SupportsBackspace_AndDoesNotEchoPassword()
    {
        var keys = new Queue<ConsoleKeyInfo>(
        [
            new('a', ConsoleKey.A, false, false, false),
            new('b', ConsoleKey.B, false, false, false),
            new('\\b', ConsoleKey.Backspace, false, false, false),
            new('c', ConsoleKey.C, false, false, false),
            new('\\r', ConsoleKey.Enter, false, false, false)
        ]);
        using var output = new StringWriter();

        var password = BootstrapPasswordInput.ReadHidden(() => keys.Dequeue(), output);

        Assert.Equal("ac", password);
        Assert.Equal(Environment.NewLine, output.ToString());
        Assert.DoesNotContain(password, output.ToString());
    }

    [Fact]
    public void ReadHidden_RejectsNullReader()
    {
        Assert.Throws<ArgumentNullException>(() =>
            BootstrapPasswordInput.ReadHidden(null!, TextWriter.Null));
    }
}
