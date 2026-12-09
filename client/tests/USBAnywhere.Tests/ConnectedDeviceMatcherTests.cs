using System.Collections.Generic;
using USBAnywhere.Models;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class ConnectedDeviceMatcherTests
{
    [Fact]
    public void FindMatch_ExactServerIpAndBusId_DisambiguatesMultiServerSameBusId()
    {
        var devices = new List<ConnectedDevice>
        {
            new() { Port = 1, ServerIP = "198.51.100.10", BusId = "1-1" },
            new() { Port = 2, ServerIP = "198.51.100.20", BusId = "1-1" }
        };

        var match = ConnectedDeviceMatcher.FindMatch(devices, "198.51.100.20", "1-1");
        Assert.NotNull(match);
        Assert.Equal(2, match!.Port);
    }

    [Fact]
    public void FindMatch_TlsLoopbackOrHostnameAlias_MatchesUniqueCandidate()
    {
        var devices = new List<ConnectedDevice>
        {
            new() { Port = 3, ServerIP = "127.0.0.1", BusId = "1-4" }
        };

        var match = ConnectedDeviceMatcher.FindMatch(devices, "198.51.100.50", "1-4");
        Assert.NotNull(match);
        Assert.Equal(3, match!.Port);
    }

    [Fact]
    public void FindMatch_AmbiguousBusIdWithUnknownServer_ReturnsNull()
    {
        var devices = new List<ConnectedDevice>
        {
            new() { Port = 1, ServerIP = "198.51.100.10", BusId = "1-1" },
            new() { Port = 2, ServerIP = "198.51.100.20", BusId = "1-1" }
        };

        var match = ConnectedDeviceMatcher.FindMatch(devices, string.Empty, "1-1");
        Assert.Null(match);
    }

    [Fact]
    public void ResolveServerIp_FallsBackToHubHeaderWhenDeviceServerIpEmpty()
    {
        var resolved = ConnectedDeviceMatcher.ResolveServerIp(
            "",
            "🖥️ 198.51.100.42 (raspberrypi)");
        Assert.Equal("198.51.100.42", resolved);
    }
}
