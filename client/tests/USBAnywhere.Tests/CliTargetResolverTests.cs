using System.Net;
using System.Threading.Tasks;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Utils;
using Xunit;

namespace USBAnywhere.Tests;

public class CliTargetResolverTests
{
    [Fact]
    public void TryParseConnectArgs_AcceptsIpHostnameMacAndVidPid()
    {
        Assert.True(App.TryParseConnectArgs(
            new[] { "--connect", "usbip-host.local", "045e:02fe" }, out string s1, out string d1));
        Assert.Equal("usbip-host.local", s1);
        Assert.Equal("045e:02fe", d1);

        Assert.True(App.TryParseConnectArgs(
            new[] { "--connect", "livingroom-tv", "045e:02fe" }, out string sHost, out string dHost));
        Assert.Equal("livingroom-tv", sHost);
        Assert.Equal("045e:02fe", dHost);

        Assert.True(App.TryParseConnectArgs(
            new[] { "--attach", "AA-BB-CC-DD-EE-FF", "vid:pid=045e:02fe" }, out string s2, out string d2));
        Assert.Equal("AA-BB-CC-DD-EE-FF", s2);
        Assert.Equal("vid:pid=045e:02fe", d2);

        Assert.True(App.TryParseConnectArgs(
            new[] { "--connect", "192.0.2.50", "1-2.3" }, out string s3, out string d3));
        Assert.Equal("192.0.2.50", s3);
        Assert.Equal("1-2.3", d3);

        Assert.False(App.TryParseConnectArgs(
            new[] { "--connect", "-badhost", "045e:02fe" }, out _, out _));
        Assert.False(App.TryParseConnectArgs(
            new[] { "--connect", "192.0.2.50", "not-a-device" }, out _, out _));
    }

    [Fact]
    public void IsHeadlessCliInvocation_RecognizesDisconnectAllAndExcludesConnect()
    {
        Assert.True(App.IsHeadlessCliInvocation(new[] { "--disconnect-all" }));
        Assert.True(App.IsHeadlessCliInvocation(new[] { "--DISCONNECT-ALL" }));
        Assert.True(App.IsHeadlessCliInvocation(new[] { "--disconnect", "1" }));
        Assert.False(App.IsHeadlessCliInvocation(new[] { "--minimized", "--connect", "usbip-host.local", "045e:02fe" }));
    }

    [Fact]
    public void InputValidator_ValidatesAndNormalizesMacAndVidPid()
    {
        Assert.True(InputValidator.IsValidMacAddress("aa:bb:cc:dd:ee:ff"));
        Assert.True(InputValidator.IsValidMacAddress("AA-BB-CC-DD-EE-FF"));
        Assert.False(InputValidator.IsValidMacAddress("aa:bb:cc:dd:ee"));
        Assert.Equal("aa:bb:cc:dd:ee:ff", InputValidator.NormalizeMacAddress("AA-BB-CC-DD-EE-FF"));

        Assert.True(InputValidator.IsValidVidPid("054c:0df2"));
        Assert.True(InputValidator.IsValidVidPid("vid:pid=1A86:7523"));
        Assert.False(InputValidator.IsValidVidPid("054c:0df"));
        Assert.Equal("1a86:7523", InputValidator.NormalizeVidPid("vid:pid=1A86:7523"));
    }

    [Fact]
    public void ResolveMacFromArpTable_MatchesHyphenAndColonMac()
    {
        const string arpSample = """
Interface: 192.0.2.10 --- 0x4
  Internet Address      Physical Address      Type
  192.0.2.1             11-22-33-44-55-66     dynamic
  192.0.2.50            dc-a6-32-aa-bb-cc     dynamic
""";
        Assert.Equal("192.0.2.50", CliTargetResolver.ResolveMacFromArpTable(arpSample, "DC:A6:32:AA:BB:CC"));
        Assert.Null(CliTargetResolver.ResolveMacFromArpTable(arpSample, "00:11:22:33:44:55"));
    }

    [Fact]
    public async Task ResolveServerAddressAsync_ResolvesIpMacPairedFavoriteAndDns()
    {
        var config = new AppConfig();
        config.PairedServers.Add(new PairedServerEntry { ServerName = "WorkshopPi", Host = "198.51.100.41" });
        config.Favorites.Add(new FavoriteDevice { ServerHostname = "LaserBox", ServerIP = "198.51.100.99", BusId = "1-2" });

        Assert.Equal("192.0.2.5", await CliTargetResolver.ResolveServerAddressAsync("192.0.2.5", config));
        Assert.Equal("198.51.100.41", await CliTargetResolver.ResolveServerAddressAsync("workshoppi", config));
        Assert.Equal("198.51.100.99", await CliTargetResolver.ResolveServerAddressAsync("LaserBox", config));

        string? macIp = await CliTargetResolver.ResolveServerAddressAsync(
            "dc:a6:32:aa:bb:cc",
            config,
            arpOutputProvider: () => Task.FromResult("  192.0.2.50            dc-a6-32-aa-bb-cc     dynamic\n"));
        Assert.Equal("192.0.2.50", macIp);

        string? dnsIp = await CliTargetResolver.ResolveServerAddressAsync(
            "myserver.local",
            config,
            dnsResolver: _ => Task.FromResult(new[]
            {
                IPAddress.Parse("fe80::1"),
                IPAddress.Parse("203.0.113.77")
            }));
        Assert.Equal("203.0.113.77", dnsIp);
    }

    [Fact]
    public void ResolveDeviceBusId_MatchesBusIdAndVidPid()
    {
        var devices = new[]
        {
            new UsbDevice { BusId = "1-2.1", HardwareId = "1a86:7523", Description = "CH340 Laser" },
            new UsbDevice { BusId = "1-3", HardwareId = "045e:02fe", Description = "Xbox Wireless Adapter" },
            new UsbDevice { BusId = "1-4", HardwareId = "054c:0df2", Description = "DualSense" }
        };

        Assert.Equal("1-2.1", CliTargetResolver.ResolveDeviceBusId("1-2.1", devices));
        Assert.Equal("1-3", CliTargetResolver.ResolveDeviceBusId("045E:02FE", devices));
        Assert.Equal("1-4", CliTargetResolver.ResolveDeviceBusId("054C:0DF2", devices));
        Assert.Equal("1-2.1", CliTargetResolver.ResolveDeviceBusId("vid:pid=1A86:7523", devices));
        Assert.Null(CliTargetResolver.ResolveDeviceBusId("dead:beef", devices));
    }
}
