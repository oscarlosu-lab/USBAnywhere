using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class KernelFeaturesTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("CAM001", true)]
    [InlineData("123456789012345", true)]
    [InlineData("1234567890123456", false)]
    [InlineData("CAM-001", false)]
    [InlineData("CAM 001", false)]
    public void IsValidUsbSerial_ValidatesAsciiAlphanumericAndLength(string? serial, bool expected)
    {
        Assert.Equal(expected, VhciNativeClient.IsValidUsbSerial(serial));
    }

    [Fact]
    public void GenerateUsbSerial_ProducesValid12CharAlphanumericSerial()
    {
        string s1 = VhciNativeClient.GenerateUsbSerial();
        string s2 = VhciNativeClient.GenerateUsbSerial();
        Assert.Equal(12, s1.Length);
        Assert.True(VhciNativeClient.IsValidUsbSerial(s1));
        Assert.NotEqual(s1, s2);
    }

    [Fact]
    public void BuildPluginPayload_WritesSerialAtExpectedAbiOffsets()
    {
        byte[] p981 = VhciNativeClient.BuildPluginPayload("192.0.2.50", "2-1", wskEvents: true, serial: "SER981", abi: VhciAbiVersion.V0981);
        Assert.Equal("SER981", Encoding.ASCII.GetString(p981, 0x450, 6));
        Assert.Equal(1, p981[0x460]);

        byte[] p982 = VhciNativeClient.BuildPluginPayload("192.0.2.50", "2-1", wskEvents: false, serial: "SER982", abi: VhciAbiVersion.V0982);
        Assert.Equal("SER982", Encoding.ASCII.GetString(p982, 0x44D, 6));
        Assert.Equal(0, p982[0x45D]);
    }

    [Theory]
    [InlineData(VhciAbiVersion.V0981)]
    [InlineData(VhciAbiVersion.V0982)]
    public void PersistentMultiSz_RoundTripsAcrossBothAbiFormats(VhciAbiVersion abi)
    {
        var input = new[]
        {
            new VhciPersistentDevice("192.0.2.50", "3240", "2-1", "CAM001", "low-latency", AttachOnce: false),
            new VhciPersistentDevice("10.0.0.5", "3240", "1-3", "", "zero-copy", AttachOnce: false)
        };
        byte[] raw = VhciNativeClient.BuildPersistentMultiSz(input, abi);
        if (abi == VhciAbiVersion.V0982)
        {
            string text = Encoding.Unicode.GetString(raw);
            Assert.Contains("recv_mode=low-latency", text);
            Assert.Contains("recv_mode=zero-copy", text);
        }
        var parsed = VhciNativeClient.ParsePersistentMultiSz(raw);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("192.0.2.50", parsed[0].Host);
        Assert.Equal("2-1", parsed[0].BusId);
        Assert.Equal("CAM001", parsed[0].Serial);
        Assert.Equal("low-latency", parsed[0].ReceiveMode);
        Assert.Equal("zero-copy", parsed[1].ReceiveMode);
    }

    [Fact]
    public void PersistentMultiSz_EmptyListProducesDoubleNullTerminator()
    {
        byte[] raw = VhciNativeClient.BuildPersistentMultiSz(Array.Empty<VhciPersistentDevice>(), VhciAbiVersion.V0981);
        Assert.Equal(4, raw.Length);
        Assert.Empty(VhciNativeClient.ParsePersistentMultiSz(raw));
    }

    [Fact]
    public void BuildPlugoutPayload_EncodesPortAllCloseOnly()
    {
        byte[] raw = VhciNativeClient.BuildPlugoutPayload(VhciNativeClient.PortAllCloseOnly);
        Assert.Equal(8, raw.Length);
        Assert.Equal(-2, BitConverter.ToInt32(raw, 4));
    }

    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(127, 128, true)]
    [InlineData(0, 30, false)]
    [InlineData(30, 0, false)]
    [InlineData(128, 128, false)]
    public void KernelConfigService_ValidatePortCounts_EnforcesBounds(int u20, int u30, bool expected)
    {
        Assert.Equal(expected, KernelConfigService.ValidatePortCounts(u20, u30, out _));
    }

    [Fact]
    public void KernelDiagnosticsService_ExportDiagnosticBundle_CreatesValidZip()
    {
        string outZip = Path.Combine(Path.GetTempPath(), $"USBAnywhere_TestDiag_{Guid.NewGuid():N}.zip");
        try
        {
            string created = KernelDiagnosticsService.ExportDiagnosticBundle(outZip, new[] { "line1", "line2" }, "Installed");
            Assert.True(File.Exists(created));
            Assert.True(new FileInfo(created).Length > 100);
        }
        finally
        {
            if (File.Exists(outZip)) File.Delete(outZip);
        }
    }

    [Theory]
    [InlineData(unchecked((int)0xE1020001), "ST_NA")]
    [InlineData(unchecked((int)0xE1020002), "ST_DEV_BUSY")]
    [InlineData(unchecked((int)0xE1020003), "ST_DEV_ERR")]
    [InlineData(unchecked((int)0xE1020004), "ST_NODEV")]
    [InlineData(unchecked((int)0xE1010001), "ST_NA")]
    [InlineData(unchecked((int)0xE1010004), "ST_NODEV")]
    [InlineData(unchecked((int)0xE1000006), "invalid USB serial")]
    public void MapAttachError_FormatsProtocolAndDriverErrorCodes(int code, string expectedToken)
    {
        string msg = VhciNativeClient.MapAttachError(code);
        Assert.Contains(expectedToken, msg);
        Assert.DoesNotContain("Unknown error", msg);
    }

    [Theory]
    [InlineData(unchecked((int)0xE1020004), true)]
    [InlineData(unchecked((int)0xE1020001), true)]
    [InlineData(unchecked((int)0xE1020002), true)]
    [InlineData(unchecked((int)0xE1010004), true)]
    [InlineData(unchecked((int)0xE1000006), false)]
    [InlineData(10061, false)]
    [InlineData(0, false)]
    public void IsTransientNotReadyError_IdentifiesRetryableProtocolErrors(int code, bool expected)
    {
        Assert.Equal(expected, VhciNativeClient.IsTransientNotReadyError(code));
    }

    [Theory]
    [InlineData(0xE1010002, false, 6000, false)] // busy after a long wait: the server already insisted
    [InlineData(0xE1020002, true, 6000, false)]
    [InlineData(0xE1010002, false, 50, true)]    // quick busy: a previous session may still be closing
    [InlineData(0xE1010001, false, 6000, true)]  // not available: unchanged, however long it took
    [InlineData(0xE1010003, true, 6000, true)]
    [InlineData(0xE1010003, false, 50, false)]
    public void ShouldRetryAttach_OnlyGivesUpOnASlowBusyAnswer(uint code, bool boundOnDemand, int ms, bool expected)
    {
        Assert.Equal(expected, VhciNativeClient.ShouldRetryAttach(unchecked((int)code), boundOnDemand, TimeSpan.FromMilliseconds(ms)));
    }

    [Fact]
    public void StripFilterFromUtf16PropertyBlob_PreservesUpperMarkerAndOtherFilters()
    {
        byte[] blob = Encoding.Unicode.GetBytes("*Upper\0usbip2_filter\0OtherFilter\0\0");
        byte[]? updated = DriverService.StripFilterFromUtf16PropertyBlob(blob, "usbip2_filter");
        Assert.NotNull(updated);
        var tokens = Encoding.Unicode.GetString(updated!).Split('\0', System.StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(new[] { "*Upper", "OtherFilter" }, tokens);

        byte[] cleanBlob = Encoding.Unicode.GetBytes("*Upper\0OtherFilter\0\0");
        Assert.Null(DriverService.StripFilterFromUtf16PropertyBlob(cleanBlob, "usbip2_filter"));
    }

    [Fact]
    public void KernelDiagnosticsService_ExportDiagnosticBundle_IncludesCustomPortableLogsEvenWhenLocked()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"USBAnywhere_TestDiagDir_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        string lockedLog = Path.Combine(tempRoot, "usbanywhere_test.log");
        string outZip = Path.Combine(tempRoot, "out.zip");
        try
        {
            using (var lockWriter = new FileStream(lockedLog, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                byte[] data = new UTF8Encoding(false).GetBytes("2026-12-08 [Info] Portable log line\n");
                lockWriter.Write(data, 0, data.Length);
                lockWriter.Flush();

                string created = KernelDiagnosticsService.ExportDiagnosticBundle(
                    outputZipPath: outZip,
                    recentUiLogs: new[] { "ui1" },
                    driverStatusText: "Installed",
                    logsDirectory: tempRoot,
                    appVersion: "3.6.8",
                    isPortableMode: true,
                    extraSummaryLines: new[] { "ReceiveMode: low-latency" });
                Assert.True(File.Exists(created));
            }

            using var zip = ZipFile.OpenRead(outZip);
            Assert.Contains(zip.Entries, e => e.FullName == "usbanywhere_test.log");
            var summaryEntry = zip.GetEntry("summary.txt");
            Assert.NotNull(summaryEntry);
            using var sr = new StreamReader(summaryEntry!.Open(), Encoding.UTF8);
            string summary = sr.ReadToEnd();
            Assert.Contains("3.6.8", summary);
            Assert.Contains("Portable", summary);
            Assert.Contains("ReceiveMode: low-latency", summary);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void KernelDiagnosticsService_GetDefaultDiagnosticZipPath_UsesExpectedPrefix()
    {
        string zipPath = KernelDiagnosticsService.GetDefaultDiagnosticZipPath(Path.GetTempPath());
        Assert.EndsWith(".zip", zipPath);
        Assert.StartsWith("USBAnywhere_Diagnostics_", Path.GetFileName(zipPath));
    }

    [Theory]
    [InlineData("es", "btn_export_log")]
    [InlineData("es", "tooltip_export_log")]
    [InlineData("es", "diag_export_title")]
    [InlineData("es", "diag_export_prompt")]
    [InlineData("es", "diag_export_failed")]
    [InlineData("en", "btn_export_log")]
    [InlineData("en", "tooltip_export_log")]
    [InlineData("en", "diag_export_title")]
    [InlineData("en", "diag_export_prompt")]
    [InlineData("en", "diag_export_failed")]
    public void LocalizationService_DiagnosticExportKeys_ExistInBothLanguages(string lang, string key)
    {
        var loc = new LocalizationService();
        string val = loc.GetText(key, lang, "test.zip");
        Assert.NotEqual(key, val);
        Assert.False(string.IsNullOrWhiteSpace(val));
    }

    [Fact]
    public void VhciNativeClient_DetectsUnsupportedDriverAbiErrorAndV0985Enum()
    {
        const int abiErr = unchecked((int)0xE1000005);
        Assert.True(VhciNativeClient.IsUnsupportedDriverAbiError(abiErr));
        Assert.False(VhciNativeClient.IsUnsupportedDriverAbiError(87));
        Assert.Equal(3, (int)VhciAbiVersion.V0985);
        Assert.Contains("0xE1000005", VhciNativeClient.MapAttachError(abiErr));
    }
}
