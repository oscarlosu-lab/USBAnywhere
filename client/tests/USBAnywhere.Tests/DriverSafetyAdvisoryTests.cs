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
}
