using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class NativeDevnodeInstallerTests
{
    [Fact]
    public void EncodeMultiSzUnicode_IsDoubleNullTerminated()
    {
        var bytes = NativeDevnodeInstaller.EncodeMultiSzUnicode(@"ROOT\USBIP_WIN2\UDE");
        Assert.True(bytes.Length >= 4);
        Assert.Equal(0, bytes[^1]);
        Assert.Equal(0, bytes[^2]);
        Assert.Equal(0, bytes[^3]);
        Assert.Equal(0, bytes[^4]);

        var parsed = NativeDevnodeInstaller.ParseMultiSzUnicode(bytes);
        Assert.Single(parsed);
        Assert.Equal(@"ROOT\USBIP_WIN2\UDE", parsed[0]);
    }

    [Fact]
    public void ContainsHardwareId_MatchesCaseInsensitively()
    {
        var bytes = Encoding.Unicode.GetBytes("ROOT\\OTHER\0ROOT\\USBIP_WIN2\\UDE\0\0");
        Assert.True(NativeDevnodeInstaller.ContainsHardwareId(bytes, @"root\usbip_win2\ude"));
        Assert.False(NativeDevnodeInstaller.ContainsHardwareId(bytes, @"ROOT\MISSING"));
    }

    [Fact]
    public void Win32StructSizes_MatchSetupApiAbi()
    {
        int expectedDevInfoSize = IntPtr.Size == 8 ? 32 : 28;
        Assert.Equal(expectedDevInfoSize, Marshal.SizeOf<NativeDevnodeInstaller.SP_DEVINFO_DATA>());
        Assert.Equal(8, Marshal.SizeOf<NativeDevnodeInstaller.SP_CLASSINSTALL_HEADER>());
        Assert.Equal(16, Marshal.SizeOf<NativeDevnodeInstaller.SP_REMOVEDEVICE_PARAMS>());
    }

    [Fact]
    public void InstallRootDeviceNode_RejectsInvalidArguments()
    {
        Assert.False(NativeDevnodeInstaller.InstallRootDeviceNode("", @"ROOT\USBIP_WIN2\UDE").Success);
        Assert.False(NativeDevnodeInstaller.InstallRootDeviceNode(@"C:\nonexistent.inf", "").Success);
        Assert.False(NativeDevnodeInstaller.InstallRootDeviceNode(@"C:\not_an_inf.txt", @"ROOT\USBIP_WIN2\UDE").Success);
        Assert.False(NativeDevnodeInstaller.InstallRootDeviceNode(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".inf"),
            @"ROOT\USBIP_WIN2\UDE").Success);
    }

    [Fact]
    public void RemoveRootDeviceNodes_RejectsEmptyHardwareId()
    {
        Assert.False(NativeDevnodeInstaller.RemoveRootDeviceNodes("").Success);
        Assert.False(NativeDevnodeInstaller.RemoveRootDeviceNodes("   ").Success);
    }
}
