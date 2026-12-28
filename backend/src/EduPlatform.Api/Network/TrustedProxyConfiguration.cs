using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace EduPlatform.Api.Network;

/// <summary>
/// Configures forwarded client addresses only for explicitly trusted proxy peers.
/// An empty allowlist disables forwarded-header processing entirely.
/// </summary>
public static class TrustedProxyConfiguration
{
    private const int DefaultForwardLimit = 1;
    private const int MaximumForwardLimit = 5;

    public static bool Configure(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);

        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        options.ForwardedHeaders = ForwardedHeaders.None;

        var configuredLimit = configuration["Network:ForwardLimit"];
        var forwardLimit = DefaultForwardLimit;
        if (!string.IsNullOrWhiteSpace(configuredLimit) &&
            (!int.TryParse(configuredLimit, NumberStyles.None, CultureInfo.InvariantCulture, out forwardLimit) ||
             forwardLimit is < 1 or > MaximumForwardLimit))
        {
            throw new InvalidOperationException(
                $"Network:ForwardLimit must be an integer between 1 and {MaximumForwardLimit}.");
        }

        options.ForwardLimit = forwardLimit;
        options.RequireHeaderSymmetry = true;

        var proxySection = configuration.GetSection("Network:TrustedProxies");
        foreach (var entry in proxySection.GetChildren())
        {
            if (!IPAddress.TryParse(entry.Value, out var address))
            {
                throw new InvalidOperationException(
                    "Network:TrustedProxies must contain only valid IP addresses.");
            }

            if (!options.KnownProxies.Contains(address))
                options.KnownProxies.Add(address);
        }

        if (options.KnownProxies.Count == 0)
            return false;

        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
        return true;
    }
}
