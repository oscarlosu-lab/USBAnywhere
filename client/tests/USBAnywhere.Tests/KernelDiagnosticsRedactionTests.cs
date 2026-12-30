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
    [InlineData("1234567", "****67")]
    [InlineData("ABCDE12345FGHIJ", "AB****IJ")]
    public void MaskSerial_MasksPrivateValuesSafely(string? input, string expected)
    {
        Assert.Equal(expected, KernelDiagnosticsService.MaskSerial(input));
    }

    [Fact]
    public void RedactSensitiveText_StripsPathsLanIpsTokensAndWebhooks()
    {
        string raw = @"Log from C:\Users\alice\AppData\Roaming\app and C:/Users/carol/tmp and /home/bob/data at 192.168.0.47 / 10.0.0.5 / fe80::1 Authorization: Bearer SECRET_JWT token=SECRET123 api_key=KEY456 user@example.com AA:BB:CC:DD:EE:FF webhook=https://hooks.example.com/abc";
        string clean = KernelDiagnosticsService.RedactSensitiveText(raw);

        Assert.DoesNotContain("alice", clean);
        Assert.DoesNotContain("carol", clean);
        Assert.DoesNotContain("bob", clean);
        Assert.DoesNotContain("192.168.0.47", clean);
        Assert.DoesNotContain("10.0.0.5", clean);
        Assert.DoesNotContain("fe80::1", clean);
        Assert.DoesNotContain("SECRET_JWT", clean);
        Assert.DoesNotContain("SECRET123", clean);
        Assert.DoesNotContain("KEY456", clean);
        Assert.DoesNotContain("user@example.com", clean);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", clean);
        Assert.DoesNotContain("https://hooks.example.com/abc", clean);
        Assert.Contains("%USERPROFILE%", clean);
        Assert.Contains("[LAN_IP]", clean);
        Assert.Contains("[REDACTED]", clean);
        Assert.Contains("[EMAIL]", clean);
        Assert.Contains("[MAC]", clean);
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
                ServerIP = "192.168.0.50",
                BusId = "1-2",
                VendorId = "046d",
                ProductId = "c52b",
                Serial = "SN9876543210",
                Description = @"Receiver at C:\Users\alice\test"
            }
        };

        string md = KernelDiagnosticsService.BuildRedactedMarkdownReport(
            appName: "USBAnywhere",
            appVersion: "4.0.0",
            isPortableMode: true,
            driverStatusText: "INSTALADO",
            connectedDevices: connected,
            persistentDevices: null,
            recentUiLogs: new[] { "Error contacting 192.168.0.50 token=XYZ999" });

        Assert.Contains("# USBAnywhere Diagnostic Report", md);
        Assert.Contains("## Connected Devices (1)", md);
        Assert.Contains("****10", md);
        Assert.DoesNotContain("SN9876543210", md);
        Assert.DoesNotContain("192.168.0.50", md);
        Assert.DoesNotContain("alice", md);
        Assert.DoesNotContain("XYZ999", md);
    }

    [Fact]
    public void ExportDiagnosticBundle_RedactsSummaryUiLogsAndLogFiles()
    {
        string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"USBAnywhere_CliDiagTest_{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(tempRoot);
        string logFile = System.IO.Path.Combine(tempRoot, "client.log");
        string outZip = System.IO.Path.Combine(tempRoot, "diag.zip");
        try
        {
            System.IO.File.WriteAllText(logFile, @"Connecting 192.168.0.47 C:\Users\alice\logs Authorization: Bearer SECRET_JWT");
            var connected = new List<ConnectedDevice>
            {
                new() { Port = 1, ServerIP = "192.168.0.47", BusId = "1-2", VendorId = "046d", ProductId = "c52b", Serial = "SN9876543210", Description = "Test Device" }
            };
            string created = KernelDiagnosticsService.ExportDiagnosticBundle(
                outputZipPath: outZip,
                recentUiLogs: new[] { @"UI 192.168.0.47 C:\Users\alice\ui Authorization: Bearer SECRET_JWT" },
                connectedDevices: connected,
                logsDirectory: tempRoot,
                appVersion: "4.0.0");

            using var zip = System.IO.Compression.ZipFile.OpenRead(created);
            foreach (string entryName in new[] { "summary.txt", "ui_activity.log", "client.log" })
            {
                using var sr = new System.IO.StreamReader(zip.GetEntry(entryName)!.Open());
                string content = sr.ReadToEnd();
                Assert.DoesNotContain("192.168.0.47", content);
                Assert.DoesNotContain("alice", content);
                Assert.DoesNotContain("SN9876543210", content);
                Assert.DoesNotContain("SECRET_JWT", content);
            }
        }
        finally
        {
            if (System.IO.Directory.Exists(tempRoot)) System.IO.Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void BuildGitHubIssueUrl_IsValidAndBounded()
    {
        string hugeMd = new string('x', 5000);
        string url = KernelDiagnosticsService.BuildGitHubIssueUrl("oscarlosu-lab/USBAnywhere", "USBAnywhere", "4.0.0", hugeMd);
        Assert.StartsWith("https://github.com/oscarlosu-lab/USBAnywhere/issues/new?", url);
        Assert.True(url.Length < 1900);
    }
}
