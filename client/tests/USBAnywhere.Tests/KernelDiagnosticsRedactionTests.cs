using System;
using System.Collections.Generic;
using USBAnywhere.Models;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class KernelDiagnosticsRedactionTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("1234", "****")]
    [InlineData("123456", "****")]
    [InlineData("1234567", "12****67")]
    [InlineData("ABCDE12345FGHIJ", "ABCD****GHIJ")]
    public void MaskSerial_MasksPrivateValuesSafely(string? input, string expected)
    {
        Assert.Equal(expected, KernelDiagnosticsService.MaskSerial(input));
    }

    [Fact]
    public void RedactSensitiveText_StripsPathsLanIpsTokensAndWebhooks()
    {
        string raw = @"Log from C:\Users\alice\AppData\Roaming\app and /home/bob/data at 192.168.1.47 / 10.0.0.5 token=SECRET123 webhook=https://hooks.example.com/abc";
        string clean = KernelDiagnosticsService.RedactSensitiveText(raw);

        Assert.DoesNotContain("alice", clean);
        Assert.DoesNotContain("bob", clean);
        Assert.DoesNotContain("192.168.1.47", clean);
        Assert.DoesNotContain("10.0.0.5", clean);
        Assert.DoesNotContain("SECRET123", clean);
        Assert.DoesNotContain("https://hooks.example.com/abc", clean);
        Assert.Contains("%USERPROFILE%", clean);
        Assert.Contains("[LAN_IP]", clean);
        Assert.Contains("[REDACTED]", clean);
        Assert.Contains("[REDACTED_WEBHOOK]", clean);
    }

    [Fact]
    public void BuildRedactedMarkdownReport_ProducesValidZeroLeakMarkdown()
    {
        var connected = new List<ConnectedDevice>
        {
            new()
            {
                Port = 1,
                ServerIP = "192.168.1.50",
                BusId = "1-2",
                VendorId = "046d",
                ProductId = "c52b",
                Serial = "SN9876543210",
                Description = @"Receiver at C:\Users\alice\test"
            }
        };

        string md = KernelDiagnosticsService.BuildRedactedMarkdownReport(
            appName: "USBAnywhere",
            appVersion: "3.8.0",
            isPortableMode: true,
            driverStatusText: "INSTALADO",
            connectedDevices: connected,
            persistentDevices: null,
            recentUiLogs: new[] { "Error contacting 192.168.1.50 token=XYZ999" });

        Assert.Contains("# USBAnywhere Diagnostic Report", md);
        Assert.Contains("## Connected Devices (1)", md);
        Assert.Contains("SN98****3210", md);
        Assert.DoesNotContain("SN9876543210", md);
        Assert.DoesNotContain("192.168.1.50", md);
        Assert.DoesNotContain("alice", md);
        Assert.DoesNotContain("XYZ999", md);
    }

    [Fact]
    public void BuildGitHubIssueUrl_IsValidAndBounded()
    {
        string hugeMd = new string('x', 5000);
        string url = KernelDiagnosticsService.BuildGitHubIssueUrl("oscarlosu-lab/USBAnywhere", "USBAnywhere", "3.8.0", hugeMd);
        Assert.StartsWith("https://github.com/oscarlosu-lab/USBAnywhere/issues/new?", url);
        Assert.True(url.Length < 1900);
    }
}
