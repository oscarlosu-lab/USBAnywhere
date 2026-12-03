using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class LogitechUnifyingQuirkTests
{
    [Fact]
    public void Win32Structs_HaveExpectedAbiSizes()
    {
        Assert.Equal(12, Marshal.SizeOf<LogitechUnifyingQuirk.HiddAttributes>());
        Assert.Equal(64, Marshal.SizeOf<LogitechUnifyingQuirk.HidpCaps>());
        Assert.Equal(72, Marshal.SizeOf<LogitechUnifyingQuirk.HidpValueCaps>());
        Assert.Equal(72, Marshal.SizeOf<LogitechUnifyingQuirk.HidpButtonCaps>());
        Assert.Equal(20, Marshal.SizeOf<LogitechUnifyingQuirk.DevPropKey>());
    }

    [Theory]
    [InlineData("046d", "c52b", true)]
    [InlineData("046D", "C52B", true)]
    [InlineData("0x046D", "0xC532", true)]
    [InlineData("046d", "c532", true)]
    [InlineData("046d", "c548", false)]
    [InlineData("046d", "c24f", false)]
    [InlineData("054c", "0ce6", false)]
    [InlineData("0bda", "5100", false)]
    [InlineData("", "c52b", false)]
    [InlineData("046d", null, false)]
    [InlineData("zzzz", "c52b", false)]
    public void IsSupportedReceiver_MatchesOnlyUnifyingDjReceivers(string? vid, string? pid, bool expected)
    {
        Assert.Equal(expected, LogitechUnifyingQuirk.IsSupportedReceiver(vid, pid));
    }

    [Theory]
    [InlineData("046d:c52b", true)]
    [InlineData("046D:C532", true)]
    [InlineData("046d:c548", false)]
    [InlineData("054c:0ce6", false)]
    [InlineData("046d", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSupportedHardwareId_ValidatesVidPidFormat(string? hardwareId, bool expected)
    {
        Assert.Equal(expected, LogitechUnifyingQuirk.IsSupportedHardwareId(hardwareId));
    }

    [Theory]
    [InlineData(@"\\?\HID#VID_046D&PID_C52B&MI_02&Col03#8&1234&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}", true)]
    [InlineData(@"\\?\hid#vid_046d&pid_c532&mi_02#7&abc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", true)]
    [InlineData(@"\\?\HID#VID_046D&PID_C52B&MI_00#8&1234&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", false)]
    [InlineData(@"\\?\HID#VID_046D&PID_C52B&MI_01#8&1234&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}", false)]
    [InlineData(@"\\?\HID#VID_046D&PID_C548&MI_02#8&1234&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsCandidateHidDevicePath_FiltersToUnifyingMi02Collections(string? path, bool expected)
    {
        Assert.Equal(expected, LogitechUnifyingQuirk.IsCandidateHidDevicePath(path));
    }

    [Fact]
    public void IsVhciAncestorMetadata_MatchesUsbip2UdeAndLegacyVhci_RejectsPhysicalControllers()
    {
        Assert.True(LogitechUnifyingQuirk.IsVhciAncestorMetadata(
            @"ROOT\USB\0001",
            "usbip2_ude",
            new[] { @"ROOT\USBIP_WIN2\UDE" }));

        Assert.True(LogitechUnifyingQuirk.IsVhciAncestorMetadata(
            @"ROOT\USBIP\0000",
            "usbip_vhci",
            new[] { @"ROOT\USBIP_VHCI" }));

        Assert.True(LogitechUnifyingQuirk.IsVhciAncestorMetadata(
            @"ROOT\USB\0002",
            null,
            Array.Empty<string>(),
            activeVhciInstanceId: @"ROOT\USB\0002"));

        Assert.False(LogitechUnifyingQuirk.IsVhciAncestorMetadata(
            @"PCI\VEN_8086&DEV_7AE0&SUBSYS_88821043&REV_11\3&11583659&0&A0",
            "USBXHCI",
            new[] { @"PCI\VEN_8086&DEV_7AE0" }));

        Assert.False(LogitechUnifyingQuirk.IsVhciAncestorMetadata(
            @"USB\ROOT_HUB30\4&1A2B3C&0&0",
            "USBHUB3",
            new[] { @"USB\ROOT_HUB30" }));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(32)]
    [InlineData(64)]
    public void BuildSwitchToStandardHidReport_BuildsZeroPaddedDjOffCommand(int length)
    {
        byte[] report = LogitechUnifyingQuirk.BuildSwitchToStandardHidReport(length);

        Assert.Equal(length, report.Length);
        Assert.Equal(0x20, report[0]);
        Assert.Equal(0xFF, report[1]);
        Assert.Equal(0x80, report[2]);
        for (int i = 3; i < report.Length; i++)
        {
            Assert.Equal(0x00, report[i]);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(257)]
    public void BuildSwitchToStandardHidReport_ThrowsOnInvalidLength(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LogitechUnifyingQuirk.BuildSwitchToStandardHidReport(length));
    }

    [Fact]
    public async Task TrySwitchVirtualReceiversCoreAsync_RetriesUntilSwitchedAndStopsEarly()
    {
        int calls = 0;
        int switched = await LogitechUnifyingQuirk.TrySwitchVirtualReceiversCoreAsync(
            () =>
            {
                calls++;
                return calls == 3
                    ? new LogitechUnifyingQuirk.SwitchPassResult(1, 0)
                    : new LogitechUnifyingQuirk.SwitchPassResult(0, 0);
            },
            new[] { 0, 0, 0, 0, 0 },
            logger: null,
            CancellationToken.None);

        Assert.Equal(1, switched);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task TrySwitchVirtualReceiversCoreAsync_StopsWhenDebouncedAndSwallowsNonCancellationErrors()
    {
        int calls = 0;
        int switched = await LogitechUnifyingQuirk.TrySwitchVirtualReceiversCoreAsync(
            () =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new InvalidOperationException("Simulated transient HID enumeration error");
                }

                return new LogitechUnifyingQuirk.SwitchPassResult(0, 1);
            },
            new[] { 0, 0, 0 },
            logger: null,
            CancellationToken.None);

        Assert.Equal(0, switched);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void DebounceHelpers_SkipWithinWindowAndExpireAfterWindow()
    {
        var cache = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        const string path = @"\\?\HID#VID_046D&PID_C52B&MI_02#test";
        var t0 = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);

        Assert.False(LogitechUnifyingQuirk.ShouldSkipRecentlySwitched(cache, path, t0, LogitechUnifyingQuirk.DefaultDebounceWindow));
        LogitechUnifyingQuirk.MarkSwitched(cache, path, t0);

        Assert.True(LogitechUnifyingQuirk.ShouldSkipRecentlySwitched(cache, path, t0.AddMilliseconds(500), LogitechUnifyingQuirk.DefaultDebounceWindow));
        Assert.False(LogitechUnifyingQuirk.ShouldSkipRecentlySwitched(cache, path, t0.AddSeconds(3), LogitechUnifyingQuirk.DefaultDebounceWindow));
    }
}
