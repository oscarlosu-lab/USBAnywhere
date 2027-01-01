using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public sealed class UsbConflictDetectorTests
{
    [Theory]
    [InlineData("vhusbdwin64", "VirtualHere USB Server")]
    [InlineData("VHUSBDWINW64", "VirtualHere USB Server")]
    [InlineData("USB Network Gate", "USB Network Gate")]
    [InlineData("usb-redirector", "USB Redirector")]
    [InlineData("FlexiHub", "FlexiHub")]
    public void Match_RecognisesOtherUsbSharingPrograms(string process, string expected) =>
        Assert.Equal(new[] { expected }, UsbConflictDetector.Match(new[] { "explorer", process }));

    [Theory]
    [InlineData("vhui64")]
    [InlineData("USBAnywhere")]
    [InlineData("USBAnywhere-Server")]
    [InlineData("explorer")]
    [InlineData("")]
    [InlineData(null)]
    public void Match_IgnoresEverythingElse(string? process) =>
        Assert.Empty(UsbConflictDetector.Match(new[] { process }));

    [Fact]
    public void Match_ReportsEachProgramOnce() =>
        Assert.Equal(
            new[] { "VirtualHere USB Server", "FlexiHub" },
            UsbConflictDetector.Match(new[] { "flexihub", "vhusbdwin64", "vhusbdwin64" }));

    [Fact]
    public void Match_Usbipd_CanCoexistWithTheClient() =>
        Assert.Empty(UsbConflictDetector.Match(new[] { "usbipd" }));

    [Fact]
    public void Detect_NeverThrows() => Assert.NotNull(UsbConflictDetector.Detect());

    [Fact]
    public void Warning_NamesTheProgramInEveryLanguage()
    {
        var localization = new LocalizationService();
        foreach (string language in LocalizationService.SupportedLanguages)
            Assert.Contains("VirtualHere", localization.GetText("log_usb_conflict", language, "VirtualHere"));
    }
}
