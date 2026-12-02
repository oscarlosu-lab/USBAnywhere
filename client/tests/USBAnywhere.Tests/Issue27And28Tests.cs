using System.Net;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class Issue27And28Tests
{
    [Fact]
    public void LocalizationService_EnglishTranslations_AreConsistent()
    {
        var loc = new LocalizationService();

        Assert.Equal("🔐 Pair", loc.GetText("btn_pair", "en"));
        Assert.Equal("🔐 Emparejar", loc.GetText("btn_pair", "es"));

        Assert.Equal("🔐 Pair Server (UA2 / 6-Digit Code)", loc.GetText("pair_title", "en"));
        Assert.Equal("Cancel", loc.GetText("pair_btn_cancel", "en"));
        Assert.Equal("🔐 Pair", loc.GetText("pair_btn_confirm", "en"));
        Assert.Equal("Paired with {0}", loc.GetText("log_paired_success", "en"));
        Assert.Equal("Local API Bearer token copied to clipboard", loc.GetText("log_api_token_copied", "en"));
        Assert.Equal("Attach mode for {0} -> {1}", loc.GetText("log_attach_mode_updated", "en"));

        Assert.Equal("Scanning subnet {0}...", loc.GetText("log_scanning_subnet", "en"));
        Assert.DoesNotContain("/24", loc.GetText("log_scanning_subnet", "en"), StringComparison.Ordinal);
        Assert.DoesNotContain("/24", loc.GetText("log_scanning_subnet", "es"), StringComparison.Ordinal);
    }

    [Fact]
    public void NetworkScanner_CidrSlash22_EnumeratesFull1022Hosts()
    {
        var cidr = NetworkScanner.BuildCidrFromInterface(
            IPAddress.Parse("192.168.3.42"),
            IPAddress.Parse("255.255.252.0"));

        Assert.Equal("192.168.3.42/22", cidr);
        Assert.Equal("192.168.0.0/22", NetworkScanner.FormatCidrDisplay(cidr));

        var hosts = NetworkScanner.EnumerateCandidateHosts(cidr);
        Assert.Equal(1022, hosts.Count);
        Assert.Contains("192.168.0.100", hosts);
        Assert.Contains("192.168.0.255", hosts);
        Assert.Contains("192.168.1.0", hosts);
        Assert.Contains("192.168.3.10", hosts);
        Assert.DoesNotContain("192.168.0.0", hosts);
        Assert.DoesNotContain("192.168.3.255", hosts);
    }

    [Fact]
    public void NetworkScanner_LegacyThreeOctetAndSmallSubnets_WorkCorrectly()
    {
        Assert.Equal("192.168.1.0/24", NetworkScanner.FormatCidrDisplay("192.168.1"));
        var legacyHosts = NetworkScanner.EnumerateCandidateHosts("192.168.1");
        Assert.Equal(254, legacyHosts.Count);
        Assert.Equal("192.168.1.1", legacyHosts[0]);
        Assert.Equal("192.168.1.254", legacyHosts[^1]);

        var slash25 = NetworkScanner.EnumerateCandidateHosts("10.0.5.200/25");
        Assert.Equal(126, slash25.Count);
        Assert.Equal("10.0.5.129", slash25[0]);
        Assert.Equal("10.0.5.254", slash25[^1]);
    }

    [Fact]
    public void NetworkScanner_LargeSlash16Subnet_CapsWindowAroundLocalHost()
    {
        var hosts = NetworkScanner.EnumerateCandidateHosts("10.20.45.77/16");
        Assert.Equal(4094, hosts.Count);
        Assert.Contains("10.20.45.77", hosts);
        Assert.Contains("10.20.45.1", hosts);
    }
}
