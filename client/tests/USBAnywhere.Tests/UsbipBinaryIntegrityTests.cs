using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Xunit;

namespace USBAnywhere.Tests;

public class UsbipBinaryIntegrityTests
{
    private static readonly string[] ForbiddenThirdPartyBinaries =
    {
        "usbipw.exe",
        "usbip.exe",
        "libusbip.dll",
        "resources.dll",
        "devnode.exe"
    };

    private static readonly Dictionary<string, string> PinnedX64DriverHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usbip2_filter.cat"] = "F259D60BDB5AD9D7A976418BFC9156B788DFCEC9B67C8D05D036EB03FB18FFE1",
        ["usbip2_filter.inf"] = "B7FE01B04793D2F83CF3407601F2C835F1A10C2618E32A52C8FDEF1DA6B79BFF",
        ["usbip2_filter.sys"] = "B93A5FC3C23D56F9B49634742374E32F269E53F764CAA2D5FCB43E3259F7ECED",
        ["usbip2_ude.cat"] = "84DD6CC5985857ADF1514A9EE202210FF3EE1384C9BE40FD49D6810E23E25F3A",
        ["usbip2_ude.inf"] = "1AE9E8DC497929DE1A6BE1291AE1DCA6A19E7FD6C0351E8C266F65DD91F15073",
        ["usbip2_ude.sys"] = "ABD4FC43DCE40E027E4ACC884CBFE92433E026206F6565C5EE5284A39441169A"
    };

    private static readonly Dictionary<string, string> PinnedArm64DriverHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usbip2_filter.cat"] = "7C7F8D6C10235A9AB907349894297B27ECB32717880390E4F9C2F205A8385117",
        ["usbip2_filter.inf"] = "437286C8742E652E414EFCEF310B866B984DC33D1E94464783F9F9B1DFF20C62",
        ["usbip2_filter.sys"] = "29734C76F96A33DCFDFBAF633997DEB8AF98DF5B8F5C11195E5AC955F0A97399",
        ["usbip2_ude.cat"] = "14C2AA313740E362256D4DA721E18751F0ECF0DC19B5C5F3887F084145A6AF78",
        ["usbip2_ude.inf"] = "04B6AC34874198FC73B6BB11C003FC89F87DF9D504F78109EB2B500D05EF09C1",
        ["usbip2_ude.sys"] = "38C64546938EA99B6C3EC69F3E5169AD79AFC47A59FACEB51CFB35D038E249A2"
    };

    private static string ComputeSha256(string filePath)
    {
        using var sha256 = SHA256.Create();
        using var stream = File.OpenRead(filePath);
        return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "");
    }

    private static string FindDirectoryUpwards(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException($"Could not locate '{relativePath}' upwards from {AppContext.BaseDirectory}");
    }

    [Theory]
    [InlineData("Portable")]
    [InlineData("Portable-ARM64")]
    public void PortableFolders_ContainZeroThirdPartyExecutablesOrDlls(string folderName)
    {
        var folder = FindDirectoryUpwards(folderName);
        foreach (var forbidden in ForbiddenThirdPartyBinaries)
        {
            var candidate = Path.Combine(folder, forbidden);
            Assert.False(File.Exists(candidate), $"Forbidden third-party binary still bundled: {candidate}");
        }
    }

    [Fact]
    public void Bundled_X64_WhqlDriverFiles_MatchPinnedHashes()
    {
        var driversDir = FindDirectoryUpwards(Path.Combine("Portable", "drivers"));
        foreach (var (fileName, expectedHash) in PinnedX64DriverHashes)
        {
            var path = Path.Combine(driversDir, fileName);
            Assert.True(File.Exists(path), $"Missing signed x64 driver file: {path}");
            Assert.Equal(expectedHash, ComputeSha256(path), ignoreCase: true);
        }
    }

    [Fact]
    public void Bundled_Arm64_WhqlDriverFiles_MatchPinnedHashes()
    {
        var driversDir = FindDirectoryUpwards(Path.Combine("Portable-ARM64", "drivers"));
        foreach (var (fileName, expectedHash) in PinnedArm64DriverHashes)
        {
            var path = Path.Combine(driversDir, fileName);
            Assert.True(File.Exists(path), $"Missing signed ARM64 driver file: {path}");
            Assert.Equal(expectedHash, ComputeSha256(path), ignoreCase: true);
        }
    }
}
