using System.Net;
using EduPlatform.Api.Network;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class TrustedProxyConfigurationTests
{
    [Fact]
    public void EmptyAllowlistDisablesForwardedHeaderProcessing()
    {
        var options = new ForwardedHeadersOptions();

        var enabled = TrustedProxyConfiguration.Configure(
            options, new ConfigurationBuilder().Build());

        Assert.False(enabled);
        Assert.Equal(ForwardedHeaders.None, options.ForwardedHeaders);
        Assert.Empty(options.KnownProxies);
        Assert.Empty(options.KnownIPNetworks);
    }

    [Fact]
    public async Task ConfiguredProxyCanSupplyTheForwardedClientAddress()
    {
        var options = CreateOptions("10.0.0.10", forwardLimit: "1");
        var context = CreateContext("10.0.0.10", "198.51.100.25");
        var middleware = CreateMiddleware(options);

        await middleware.Invoke(context);

        Assert.Equal(IPAddress.Parse("198.51.100.25"), context.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task ConfiguredTrustedProxyNetworkCanSupplyForwardedClientAddress()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Network:TrustedProxies:0"] = "10.0.0.0/24",
                ["Network:ForwardLimit"] = "1"
            })
            .Build();
        var options = new ForwardedHeadersOptions();

        Assert.True(TrustedProxyConfiguration.Configure(options, configuration));
        Assert.Single(options.KnownIPNetworks);

        var context = CreateContext("10.0.0.20", "198.51.100.25");
        await CreateMiddleware(options).Invoke(context);

        Assert.Equal(IPAddress.Parse("198.51.100.25"), context.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task UntrustedPeerCannotOverrideItsAddressWithForwardedHeaders()
    {
        var options = CreateOptions("10.0.0.10", forwardLimit: "1");
        var context = CreateContext("203.0.113.20", "198.51.100.25");
        var middleware = CreateMiddleware(options);

        await middleware.Invoke(context);

        Assert.Equal(IPAddress.Parse("203.0.113.20"), context.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData("invalid")]
    public void ForwardLimitMustBeBounded(string forwardLimit)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Network:ForwardLimit"] = forwardLimit
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            TrustedProxyConfiguration.Configure(new ForwardedHeadersOptions(), configuration));
    }

    [Fact]
    public void InvalidTrustedProxyAddressIsRejected()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Network:TrustedProxies:0"] = "not-an-ip-address"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            TrustedProxyConfiguration.Configure(new ForwardedHeadersOptions(), configuration));
    }

    private static ForwardedHeadersOptions CreateOptions(string trustedProxy, string forwardLimit)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Network:TrustedProxies:0"] = trustedProxy,
                ["Network:ForwardLimit"] = forwardLimit
            })
            .Build();
        var options = new ForwardedHeadersOptions();

        Assert.True(TrustedProxyConfiguration.Configure(options, configuration));
        return options;
    }

    private static DefaultHttpContext CreateContext(string remoteAddress, string forwardedAddress)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
        context.Request.Headers["X-Forwarded-For"] = forwardedAddress;
        return context;
    }

    private static ForwardedHeadersMiddleware CreateMiddleware(ForwardedHeadersOptions options) =>
        new(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));
}
