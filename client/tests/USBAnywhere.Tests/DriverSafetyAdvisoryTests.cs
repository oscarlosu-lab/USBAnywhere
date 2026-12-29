using System;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public sealed class DriverSafetyAdvisoryTests
{
    [Fact]
    public void EvaluateDriverSafetyAdvisory_FlagsWin1125H2AndOldUdeInf()
    {
        const string oldInf = "DriverVer = 05/01/2026,0.9.8.1";
        var adv = DriverService.EvaluateDriverSafetyAdvisory(oldInf, new Version(10, 0, 26200, 0));

        Assert.True(adv.IsWin1125H2OrNewer);
        Assert.True(adv.HasKnownMdlBugRisk);
        Assert.False(string.IsNullOrWhiteSpace(adv.WarningMessage));
    }

    [Fact]
    public void EvaluateDriverSafetyAdvisory_CleanOnWin1123H2WithCurrentInf()
    {
        const string currentInf = "DriverVer = 09/22/2026,12.1.30.403";
        var adv = DriverService.EvaluateDriverSafetyAdvisory(currentInf, new Version(10, 0, 22631, 0));

        Assert.False(adv.IsWin1125H2OrNewer);
        Assert.False(adv.HasKnownMdlBugRisk);
        Assert.Null(adv.WarningMessage);
    }

    [Theory]
    [InlineData(@"\SystemRoot\System32\DriverStore\FileRepository\usbip2_ude.inf_amd64_1\usbip2_ude.sys", @"C:\Windows", @"C:\Windows\System32\DriverStore\FileRepository\usbip2_ude.inf_amd64_1\usbip2_ude.sys")]
    [InlineData(@"\??\C:\Windows\System32\drivers\usbip2_ude.sys", @"C:\Windows", @"C:\Windows\System32\drivers\usbip2_ude.sys")]
    [InlineData(@"System32\drivers\usbip2_filter.sys", @"C:\Windows", @"C:\Windows\System32\drivers\usbip2_filter.sys")]
    [InlineData("", @"C:\Windows", null)]
    [InlineData(null, @"C:\Windows", null)]
    public void DriverService_ResolveServiceImagePath_HandlesSystemRootDevicePrefixAndRelative(
        string? raw, string windowsDir, string? expected)
    {
        Assert.Equal(expected, DriverService.ResolveServiceImagePath(raw, windowsDir));
    }

    [Theory]
    [InlineData(true, false, false, false, true, false, false, true, false)]   // fresh install with upgradeOnly=true
    [InlineData(true, false, false, false, true, false, false, false, true)]   // fresh install with upgradeOnly=false
    [InlineData(true, true, true, false, true, true, true, true, false)]       // up-to-date
    [InlineData(true, true, false, false, true, true, true, true, true)]       // outdated UDE
    [InlineData(true, true, true, false, true, true, false, true, true)]       // outdated filter on normal OS
    [InlineData(true, true, true, true, true, true, false, true, false)]       // outdated filter on PortableOS
    [InlineData(false, false, false, false, false, false, false, false, false)] // missing bundled files
    public void DriverService_EvaluateNeedsDriverUpdate_CoversUpgradeAndFreshCases(
        bool bundledUde,
        bool installedUde,
        bool udeMatches,
        bool isPortableOs,
        bool bundledFilter,
        bool installedFilter,
        bool filterMatches,
        bool upgradeOnly,
        bool expected)
    {
        Assert.Equal(expected, DriverService.EvaluateNeedsDriverUpdate(
            bundledUde, installedUde, udeMatches, isPortableOs, bundledFilter, installedFilter, filterMatches, upgradeOnly));
    }
}
